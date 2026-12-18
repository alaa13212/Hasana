using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class TriageTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _design;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _design = await _workspace.CreateTeamAsync("Design");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignTeamAsync(_task, _engineering);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_lead_Dispatchers_and_Parent_leads_triage_an_Intake_item_and_nobody_else_does()
    {
        long platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (_engineering, TeamRole.Dispatcher));
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Lead));
        long below = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignTeamAsync(below, platform);
        long other = await _mona.QuickAddAsync(_project, "Colour the hero");

        foreach ((TestWorkspace.Member member, long task) in new[] { (_lina, _task), (dana, _task), (_lina, below), (dana, below), (sara, below) })
            Assert.True((await member.Tasks.GetTaskAsync(task, Ct)).Triage.CanTriage);

        foreach (TestWorkspace.Member member in new[] { _mona, _omar, sara, _workspace.Admin })
        {
            Assert.False((await member.Tasks.GetTaskAsync(_task, Ct)).Triage.CanTriage);
            Assert.Empty(await Intake(member).GetOriginalsAsync(_task, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => AskAsync(member, "When?"));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => DeclineAsync(member, (_task, "No")));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => MergeAsync(member, (_task, other)));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => ForwardAsync(member, (_task, _design)));
        }
    }

    [Fact]
    public async Task Only_a_task_waiting_in_an_Intake_is_triaged()
    {
        long own = await _mona.QuickAddAsync(_project, "Ink the hero");
        await TestWorkspace.AssertRefusedAsync(Refusal.NotInIntake, () => DeclineAsync(_lina, (own, "No")));
        await _lina.AssignAsync(_task, _omar.Id);

        Assert.False((await _lina.Tasks.GetTaskAsync(_task, Ct)).Triage.CanTriage);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotInIntake, () => DeclineAsync(_lina, (_task, "No")));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotInIntake, () => ForwardAsync(_lina, (_task, _design)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => DeclineAsync(_lina, (TestWorkspace.UNKNOWN_ID, "No")));
    }

    [Fact]
    public async Task Asking_the_Requester_adds_the_question_as_a_comment_tells_them_and_keeps_the_task_waiting()
    {
        await AskAsync(_lina, "  Which hero?  ");

        CommentView comment = Assert.Single(await _workspace.Server.Api<ICommentService>(_mona.Browser).GetCommentsAsync(_task, Ct));
        Assert.Equal(("<p>Which hero?</p>\n", "Lina Haddad"), (comment.BodyHtml, comment.Author.Name));
        InboxItemView item = Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((NoticeKind.QuestionAsked, _task, "⁨Lina Haddad⁩ asked you about ⁨Sketch the hero⁩"), (item.Kind, item.TaskId, item.Text));
        Assert.Equal(ActivityKind.AskedRequester, (await ActivityAsync(_mona, _task))[0].Kind);
        Assert.Equal([_task], await WaitingAsync(_engineering));
    }

    [Fact]
    public async Task A_question_needs_words_and_a_Requester()
    {
        long own = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignAsync(own, _mona.Id);
        await _mona.ReturnAsync(own, "Too busy");
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Lead));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingQuestion, () => AskAsync(_lina, "  "));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequester,
            () => Intake(huda).AskRequesterAsync(new AskRequesterForm { TaskId = own, Question = "Why?" }, Ct));
    }

    [Fact]
    public async Task Declining_needs_a_reason_rejects_the_task_and_tells_the_Requester()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeclineReason, () => DeclineAsync(_lina, (_task, "  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeclineReasonTooLong, () => DeclineAsync(_lina, (_task, new string('a', DeclineForm.MAX_REASON_LENGTH + 1))));

        await DeclineAsync(_lina, (_task, "  Out of scope  "));

        Assert.Equal(WorkStatus.Rejected, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Status);
        Assert.Empty(await WaitingAsync(_engineering));
        IReadOnlyList<ActivityView> history = await ActivityAsync(_mona, _task);
        Assert.Contains(history, entry => entry is { Kind: ActivityKind.Declined, To: "Out of scope" });
        Assert.Contains(history, entry => entry is { Kind: ActivityKind.StatusChanged, To: nameof(WorkStatus.Rejected) });
        InboxItemView item = Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((NoticeKind.Declined, "⁨Lina Haddad⁩ declined ⁨Sketch the hero⁩"), (item.Kind, item.Text));
    }

    [Fact]
    public async Task Declining_a_task_under_review_ends_the_round()
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { TeamId = _engineering }] }, Ct);

        await DeclineAsync(_lina, (_task, "Out of scope"));

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((WorkStatus.Rejected, true), (detail.Status, Assert.Single(detail.Review!.Deliverables).IsOver));
    }

    [Fact]
    public async Task Merging_a_duplicate_rejects_it_and_records_the_merge_on_both_tasks()
    {
        long original = await _mona.QuickAddAsync(_project, "Draw the hero");

        await MergeAsync(_lina, (_task, original));

        Assert.Equal(WorkStatus.Rejected, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Status);
        Assert.Equal(WorkStatus.ToDo, (await _mona.Tasks.GetTaskAsync(original, Ct)).Status);
        Assert.Empty(await WaitingAsync(_engineering));
        Assert.Contains(await ActivityAsync(_mona, _task), entry => entry is { Kind: ActivityKind.MergedInto, To: "Draw the hero" });
        Assert.Contains(await ActivityAsync(_mona, original), entry => entry is { Kind: ActivityKind.MergedFrom, To: "Sketch the hero" });
        InboxItemView item = Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((NoticeKind.MergedAsDuplicate, _task, "⁨Lina Haddad⁩ closed ⁨Sketch the hero⁩ as a duplicate"), (item.Kind, item.TaskId, item.Text));
    }

    [Fact]
    public async Task The_history_of_a_merge_does_not_name_a_task_the_reader_may_not_read()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long original = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.AssignTeamAsync(original, _engineering);

        await MergeAsync(_lina, (_task, original));

        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Nora Aziz");
        Assert.Null(Assert.Single(await ActivityAsync(outsider, _task), entry => entry.Kind == ActivityKind.MergedInto).To);
    }

    [Fact]
    public async Task A_duplicate_is_merged_into_another_readable_task_that_is_not_Rejected()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Merge teams");
        long rejected = await _mona.QuickAddAsync(_project, "Draw the hero");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = rejected, Status = WorkStatus.Rejected }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.MergeIntoItself, () => MergeAsync(_lina, (_task, _task)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MergeIntoRejected, () => MergeAsync(_lina, (_task, rejected)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => MergeAsync(_lina, (_task, hidden)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => Intake(_lina).MergeAsync(new MergeDuplicateForm { TaskId = _task }, Ct));
    }

    [Fact]
    public async Task The_likely_originals_are_the_readable_open_tasks_of_the_project_and_the_team()
    {
        long sibling = await _mona.QuickAddAsync(_project, "Ink the hero");
        long done = await _mona.QuickAddAsync(_project, "Done already");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        long theirs = await _lina.CreateProjectAsync("Engine", _engineering);
        long engine = await _lina.QuickAddAsync(theirs, "Rig the hero");
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Lead));
        await dana.QuickAddAsync(await dana.CreateProjectAsync("Site", _design), "Unrelated");

        IReadOnlyList<OriginalChoice> originals = await Intake(_lina).GetOriginalsAsync(_task, Ct);

        Assert.Equal([engine, sibling], originals.Select(choice => choice.Id));
    }

    [Fact]
    public async Task Forwarding_moves_the_task_keeping_its_Requester_Suggested_assignee_and_age()
    {
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Lead));
        long suggested = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignAsync(suggested, _omar.Id);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(3));
        long newer = await _mona.QuickAddAsync(_project, "Colour the hero");
        await _mona.AssignTeamAsync(newer, _design);

        await ForwardAsync(_lina, (suggested, _design));

        IReadOnlyList<IntakeRow> rows = Assert.Single(await Intake(dana).GetIntakeAsync(new IntakeQuery { TeamId = _design }, Ct)).Tasks;
        Assert.Equal([suggested, newer], rows.Select(row => row.Id));
        Assert.Equal(("Mona Al-Saud", "Omar Salem"), (rows[0].Requester!.Name, rows[0].SuggestedAssignee!.Name));
        Assert.Equal([_task], await WaitingAsync(_engineering));
        ActivityView entry = (await ActivityAsync(_mona, suggested))[0];
        Assert.Equal((ActivityKind.Forwarded, "Engineering", "Design", "Lina Haddad"), (entry.Kind, entry.From, entry.To, entry.Actor.Name));
        Assert.Contains(await Inbox(dana).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == suggested);
    }

    [Fact]
    public async Task Sending_an_Intake_item_to_another_team_by_assigning_it_is_a_Forward_too()
    {
        long suggested = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignAsync(suggested, _omar.Id);

        await _lina.AssignTeamAsync(suggested, _design);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(suggested, Ct);
        Assert.Equal(("Design", "Omar Salem", "Mona Al-Saud"), (detail.AssigneeTeam!.Name, detail.SuggestedAssignee!.Name, detail.Requester!.Name));
        Assert.Equal(ActivityKind.Forwarded, (await ActivityAsync(_mona, suggested))[0].Kind);
    }

    [Fact]
    public async Task A_Forward_goes_to_another_team_that_exists()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AlreadyInThatIntake, () => ForwardAsync(_lina, (_task, _engineering)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => ForwardAsync(_lina, (_task, TestWorkspace.UNKNOWN_ID)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Intake(_lina).ForwardAsync(new SendToTeamForm { TaskId = _task }, Ct));
    }

    [Fact]
    public async Task A_member_claims_from_the_Intake_of_a_team_that_allows_claiming()
    {
        Assert.False((await _omar.Tasks.GetTaskAsync(_task, Ct)).Triage.CanClaim);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClaimNotAllowed, () => Intake(_omar).ClaimAsync(_task, Ct));
        await _workspace.AllowClaimingAsync(_engineering);
        Assert.True((await _omar.Tasks.GetTaskAsync(_task, Ct)).Triage.CanClaim);

        await Intake(_omar).ClaimAsync(_task, Ct);

        Assert.Equal("Omar Salem", (await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Name);
        Assert.Empty(await WaitingAsync(_engineering));
        ActivityView entry = (await ActivityAsync(_mona, _task))[0];
        Assert.Equal((ActivityKind.Assigned, "Omar Salem", "Omar Salem"), (entry.Kind, entry.Actor.Name, entry.Target!.Name));
        Assert.Empty(await Inbox(_omar).GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Fact]
    public async Task A_member_gives_an_Intake_item_to_nobody_but_may_send_it_to_another_team()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _omar.Id, Role = TeamRole.Member }, Ct);
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Member));

        Assert.Empty(await _omar.Tasks.GetAssignableAsync(_task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => _omar.AssignAsync(_task, _omar.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => _omar.AssignAsync(_task, _lina.Id));
        await _omar.AssignAsync(_task, dana.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Design", null, "Dana Omar"), (detail.AssigneeTeam!.Name, detail.Assignee?.Name, detail.SuggestedAssignee!.Name));
    }

    [Fact]
    public async Task Claiming_is_for_members_of_the_team_itself()
    {
        await _workspace.AllowClaimingAsync(_engineering);
        TestWorkspace.Member gus = await _workspace.AddPersonToAsync("Gus Farouk", (_engineering, TeamRole.Guest));

        foreach (TestWorkspace.Member member in new[] { _mona, gus, _lina })
        {
            Assert.False((await member.Tasks.GetTaskAsync(_task, Ct)).Triage.CanClaim);
            await TestWorkspace.AssertRefusedAsync(Refusal.ClaimNotAllowed, () => Intake(member).ClaimAsync(_task, Ct));
        }
    }

    [Fact]
    public async Task Two_claims_at_the_same_time_give_the_task_to_one()
    {
        await _workspace.AllowClaimingAsync(_engineering);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_engineering, TeamRole.Member));

        for (int round = 0; round < 5; round++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Frame {round}");
            await _mona.AssignTeamAsync(task, _engineering);

            Refusal?[] outcomes = await Task.WhenAll(OutcomeAsync(Intake(_omar).ClaimAsync(task, Ct)), OutcomeAsync(Intake(sara).ClaimAsync(task, Ct)));

            Assert.Equal([null, Refusal.NotInIntake], outcomes.Order());
            Assert.Single(await ActivityAsync(_mona, task), entry => entry.Kind == ActivityKind.Assigned);
        }
    }

    [Fact]
    public async Task A_Decline_and_a_Forward_at_the_same_time_act_once()
    {
        for (int round = 0; round < 5; round++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Frame {round}");
            await _mona.AssignTeamAsync(task, _engineering);

            Refusal?[] outcomes = await Task.WhenAll(OutcomeAsync(DeclineAsync(_lina, (task, "No"))), OutcomeAsync(ForwardAsync(_lina, (task, _design))));

            Assert.Single(outcomes, outcome => outcome is null);
        }
    }

    [Fact]
    public async Task A_question_that_mentions_the_Requester_tells_them_once()
    {
        await AskAsync(_lina, $"[Mona](hasana:person/{_mona.Id}) which hero?");

        Assert.Equal(NoticeKind.MentionedYou, Assert.Single(await Inbox(_mona).GetItemsAsync(InboxQueue.Activity, Ct)).Kind);
    }

    [Fact]
    public async Task A_task_reopened_while_it_is_declined_waits_in_the_Intake_unless_it_is_Rejected()
    {
        for (int round = 0; round < 10; round++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Frame {round}");
            await _mona.AssignTeamAsync(task, _engineering);

            await Task.WhenAll(DeclineAsync(_lina, (task, "No")), _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct));

            bool isRejected = (await _mona.Tasks.GetTaskAsync(task, Ct)).Status == WorkStatus.Rejected;
            Assert.Equal(!isRejected, (await WaitingAsync(_engineering)).Contains(task));
        }
    }

    private static async Task<Refusal?> OutcomeAsync(Task call)
    {
        try
        {
            await call;
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    private IIntakeService Intake(TestWorkspace.Member member) => _workspace.Server.Api<IIntakeService>(member.Browser);

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(TestWorkspace.Member member, long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(taskId, Ct);

    private async Task<IEnumerable<long>> WaitingAsync(long teamId) =>
        (await Intake(_mona).GetIntakeAsync(new IntakeQuery { TeamId = teamId }, Ct))[0].Tasks.Select(row => row.Id).ToList();

    private Task AskAsync(TestWorkspace.Member member, string question) =>
        Intake(member).AskRequesterAsync(new AskRequesterForm { TaskId = _task, Question = question }, Ct);

    private Task DeclineAsync(TestWorkspace.Member member, (long TaskId, string Reason) decline) =>
        Intake(member).DeclineAsync(new DeclineForm { TaskId = decline.TaskId, Reason = decline.Reason }, Ct);

    private Task MergeAsync(TestWorkspace.Member member, (long TaskId, long OriginalId) merge) =>
        Intake(member).MergeAsync(new MergeDuplicateForm { TaskId = merge.TaskId, OriginalId = merge.OriginalId }, Ct);

    private Task ForwardAsync(TestWorkspace.Member member, (long TaskId, long TeamId) forward) =>
        Intake(member).ForwardAsync(new SendToTeamForm { TaskId = forward.TaskId, TeamId = forward.TeamId }, Ct);
}
