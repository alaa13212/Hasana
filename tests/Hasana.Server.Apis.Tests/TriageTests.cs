using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class TriageTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _design;
    private long _task;

    private ArtAndEngineeringCast _cast = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAsync(postgres));
        _design = await _cast.Workspace.CreateTeamAsync("Design");
        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task The_lead_Dispatchers_and_Parent_leads_triage_an_Intake_item_and_nobody_else_does()
    {
        long platform = await _cast.Workspace.CreateTeamAsync("Platform", _cast.EngineeringId);
        TestWorkspace.Member dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_cast.EngineeringId, TeamRole.Dispatcher));
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Lead));
        long below = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await _cast.Mona.AssignTeamAsync(below, platform);
        long other = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Colour the hero");

        foreach ((TestWorkspace.Member member, long task) in new[] { (_cast.Lina, _task), (dana, _task), (_cast.Lina, below), (dana, below), (sara, below) })
            Assert.True((await member.Tasks.GetTaskAsync(task, Ct)).Triage.CanTriage);

        foreach (TestWorkspace.Member member in new[] { _cast.Mona, _cast.Omar, sara, _cast.Workspace.Admin })
        {
            Assert.False((await member.Tasks.GetTaskAsync(_task, Ct)).Triage.CanTriage);
            Assert.Empty(await FindOriginalsAsync(member, string.Empty));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => AskAsync(member, "When?"));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => DeclineAsync(member, (_task, "No")));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => MergeAsync(member, (_task, other)));
            await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => ForwardAsync(member, (_task, _design)));
        }
    }

    [Fact]
    public async Task Only_a_task_waiting_in_an_Intake_is_triaged()
    {
        long own = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await TestWorkspace.AssertRefusedAsync(Refusal.NotInIntake, () => DeclineAsync(_cast.Lina, (own, "No")));
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);

        Assert.False((await _cast.Lina.Tasks.GetTaskAsync(_task, Ct)).Triage.CanTriage);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotInIntake, () => DeclineAsync(_cast.Lina, (_task, "No")));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotInIntake, () => ForwardAsync(_cast.Lina, (_task, _design)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => DeclineAsync(_cast.Lina, (TestWorkspace.UNKNOWN_ID, "No")));
    }

    [Fact]
    public async Task Asking_the_Requester_adds_the_question_as_a_comment_tells_them_and_keeps_the_task_waiting()
    {
        await AskAsync(_cast.Lina, "  Which hero?  ");

        CommentView comment = Assert.Single(await _cast.Workspace.Server.Api<ICommentService>(_cast.Mona.Browser).GetCommentsAsync(_task, Ct));
        Assert.Equal(("<p dir=\"ltr\">Which hero?</p>\n", "Lina Haddad"), (comment.BodyHtml, comment.Author.Name));
        InboxItemView item = Assert.Single(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((NoticeKind.QuestionAsked, _task, "⁨Lina Haddad⁩ asked you about ⁨Sketch the hero⁩"), (item.Kind, item.TaskId, item.Text));
        Assert.Equal(ActivityKind.AskedRequester, (await ActivityAsync(_cast.Mona, _task))[0].Kind);
        Assert.Equal([_task], await WaitingAsync(_cast.EngineeringId));
    }

    [Fact]
    public async Task A_question_needs_words_and_a_Requester()
    {
        long own = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await _cast.Mona.AssignAsync(own, _cast.Mona.Id);
        await _cast.Mona.ReturnAsync(own, "Too busy");
        TestWorkspace.Member huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Lead));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingQuestion, () => AskAsync(_cast.Lina, "  "));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequester,
            () => Intake(huda).AskRequesterAsync(new AskRequesterForm { TaskId = own, Question = "Why?" }, Ct));
    }

    [Fact]
    public async Task Declining_needs_a_reason_rejects_the_task_and_tells_the_Requester()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeclineReason, () => DeclineAsync(_cast.Lina, (_task, "  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeclineReasonTooLong, () => DeclineAsync(_cast.Lina, (_task, new string('a', DeclineForm.MAX_REASON_LENGTH + 1))));

        await DeclineAsync(_cast.Lina, (_task, "  Out of scope  "));

        Assert.Equal(WorkStatus.Rejected, (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Status);
        Assert.Empty(await WaitingAsync(_cast.EngineeringId));
        IReadOnlyList<ActivityView> history = await ActivityAsync(_cast.Mona, _task);
        Assert.Contains(history, entry => entry is { Kind: ActivityKind.Declined, To: "Out of scope" });
        Assert.Contains(history, entry => entry is { Kind: ActivityKind.StatusChanged, To: nameof(WorkStatus.Rejected) });
        InboxItemView item = Assert.Single(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((NoticeKind.Declined, "⁨Lina Haddad⁩ declined ⁨Sketch the hero⁩"), (item.Kind, item.Text));
    }

    [Fact]
    public async Task Declining_a_task_under_review_ends_the_round()
    {
        await _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { TeamId = _cast.EngineeringId }] }, Ct);

        await DeclineAsync(_cast.Lina, (_task, "Out of scope"));

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((WorkStatus.Rejected, true), (detail.Status, Assert.Single(detail.Review!.Deliverables).IsOver));
    }

    [Fact]
    public async Task Merging_a_duplicate_rejects_it_and_records_the_merge_on_both_tasks()
    {
        long original = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Draw the hero");

        await MergeAsync(_cast.Lina, (_task, original));

        Assert.Equal(WorkStatus.Rejected, (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Status);
        Assert.Equal(WorkStatus.ToDo, (await _cast.Mona.Tasks.GetTaskAsync(original, Ct)).Status);
        Assert.Empty(await WaitingAsync(_cast.EngineeringId));
        Assert.Contains(await ActivityAsync(_cast.Mona, _task), entry => entry is { Kind: ActivityKind.MergedInto, To: "Draw the hero" });
        Assert.Contains(await ActivityAsync(_cast.Mona, original), entry => entry is { Kind: ActivityKind.MergedFrom, To: "Sketch the hero" });
        InboxItemView item = Assert.Single(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct));
        Assert.Equal((NoticeKind.MergedAsDuplicate, _task, "⁨Lina Haddad⁩ closed ⁨Sketch the hero⁩ as a duplicate"), (item.Kind, item.TaskId, item.Text));
    }

    [Fact]
    public async Task The_history_of_a_merge_does_not_name_a_task_the_reader_may_not_read()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long original = await _cast.Mona.QuickAddAsync(secret, "Merge teams");
        await _cast.Mona.AssignTeamAsync(original, _cast.EngineeringId);

        await MergeAsync(_cast.Lina, (_task, original));

        TestWorkspace.Member outsider = await _cast.Workspace.AddPersonAsync("Nora Aziz");
        Assert.Null(Assert.Single(await ActivityAsync(outsider, _task), entry => entry.Kind == ActivityKind.MergedInto).To);
    }

    [Fact]
    public async Task A_duplicate_is_merged_into_another_readable_task_that_is_not_Rejected()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long hidden = await _cast.Mona.QuickAddAsync(secret, "Merge teams");
        long rejected = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Draw the hero");
        await _cast.Workspace.SetStatusDirectlyAsync(rejected, WorkStatus.Rejected);

        await TestWorkspace.AssertRefusedAsync(Refusal.MergeIntoItself, () => MergeAsync(_cast.Lina, (_task, _task)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MergeIntoRejected, () => MergeAsync(_cast.Lina, (_task, rejected)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => MergeAsync(_cast.Lina, (_task, hidden)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => Intake(_cast.Lina).MergeAsync(new MergeDuplicateForm { TaskId = _task }, Ct));
    }

    [Fact]
    public async Task The_likely_originals_are_the_readable_open_tasks_of_the_project_and_the_team_those_named_most_like_it_first()
    {
        long sibling = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        long done = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Done already");
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        long theirs = await _cast.Lina.CreateProjectAsync("Engine", _cast.EngineeringId);
        long engine = await _cast.Lina.QuickAddAsync(theirs, "Rig the hero");
        TestWorkspace.Member dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Lead));
        await dana.QuickAddAsync(await dana.CreateProjectAsync("Site", _design), "Unrelated");

        long twin = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero again");
        long newest = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Book a room");

        IReadOnlyList<SearchSuggestion> originals = await FindOriginalsAsync(_cast.Lina, string.Empty);

        Assert.Equal(twin, originals[0].Id);
        Assert.Equal(newest, originals[^1].Id);
        Assert.Equal([sibling, engine, twin, newest], originals.Select(choice => choice.Id).Order());
    }

    [Fact]
    public async Task Typed_words_find_an_original_anywhere_the_triager_reads_open_ones_first_and_no_Rejected_or_hidden_one()
    {
        long elsewhere = await _cast.Lina.QuickAddAsync(await _cast.Lina.CreateProjectAsync("Engine", _cast.EngineeringId), "Rig the hero");
        long done = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch hero");
        await _cast.Workspace.SetStatusDirectlyAsync(done, WorkStatus.Done);
        long rejected = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Colour the hero");
        await _cast.Workspace.SetStatusDirectlyAsync(rejected, WorkStatus.Rejected);
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        await _cast.Mona.QuickAddAsync(secret, "Hide the hero");

        IReadOnlyList<SearchSuggestion> found = await FindOriginalsAsync(_cast.Lina, "hero");

        Assert.Equal([(elsewhere, "Engine"), (done, found[1].Detail)], found.Select(choice => (choice.Id, choice.Detail)));
    }

    [Fact]
    public async Task Undoing_a_Forward_puts_the_task_back_in_the_Intake_with_its_age_and_tells_nobody_of_the_other_team()
    {
        TestWorkspace.Member dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Lead));
        IReadOnlyList<ActivityView> before = await ActivityAsync(_cast.Mona, _task);

        AssignmentChangeResult forwarded = await Intake(_cast.Lina).ForwardAsync(new SendToTeamForm { TaskId = _task, TeamId = _design, IsNoticeHeld = true }, Ct);
        Assert.Equal(("Design", true), (forwarded.TeamName, forwarded.IsInIntake));
        Assert.Empty(await WaitingAsync(_cast.EngineeringId));
        await _cast.Lina.Undo.UndoAsync(forwarded.UndoToken!.Value, Ct);

        Assert.Equal([_task], await WaitingAsync(_cast.EngineeringId));
        Assert.Equal(before, await ActivityAsync(_cast.Mona, _task));
        Assert.Empty(await Inbox(dana).GetItemsAsync(InboxQueue.TeamIntake, Ct));
    }

    [Fact]
    public async Task A_held_Forward_tells_the_other_team_once_the_offer_to_undo_it_closes()
    {
        TestWorkspace.Member dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Lead));

        AssignmentChangeResult forwarded = await Intake(_cast.Lina).ForwardAsync(new SendToTeamForm { TaskId = _task, TeamId = _design, IsNoticeHeld = true }, Ct);
        Assert.Empty(await Inbox(dana).GetItemsAsync(InboxQueue.TeamIntake, Ct));
        await _cast.Lina.Undo.CloseAsync(forwarded.UndoToken!.Value, Ct);

        Assert.Equal(_task, Assert.Single(await Inbox(dana).GetItemsAsync(InboxQueue.TeamIntake, Ct)).TaskId);
    }

    [Fact]
    public async Task Forwarding_moves_the_task_keeping_its_Requester_Suggested_assignee_and_age()
    {
        TestWorkspace.Member dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Lead));
        long suggested = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await _cast.Mona.AssignAsync(suggested, _cast.Omar.Id);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(3));
        long newer = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Colour the hero");
        await _cast.Mona.AssignTeamAsync(newer, _design);

        await ForwardAsync(_cast.Lina, (suggested, _design));

        IReadOnlyList<IntakeRow> rows = Assert.Single(await Intake(dana).GetIntakeAsync(new IntakeQuery { TeamId = _design }, Ct)).Tasks;
        Assert.Equal([suggested, newer], rows.Select(row => row.Id));
        Assert.Equal(("Mona Al-Saud", "Omar Salem"), (rows[0].Requester!.Name, rows[0].SuggestedAssignee!.Name));
        Assert.Equal([_task], await WaitingAsync(_cast.EngineeringId));
        ActivityView entry = (await ActivityAsync(_cast.Mona, suggested))[0];
        Assert.Equal((ActivityKind.Forwarded, "Engineering", "Design", "Lina Haddad"), (entry.Kind, entry.From, entry.To, entry.Actor.Name));
        Assert.Contains(await Inbox(dana).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == suggested);
    }

    [Fact]
    public async Task Sending_an_Intake_item_to_another_team_by_assigning_it_is_a_Forward_too()
    {
        long suggested = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await _cast.Mona.AssignAsync(suggested, _cast.Omar.Id);

        await _cast.Lina.AssignTeamAsync(suggested, _design);

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(suggested, Ct);
        Assert.Equal(("Design", "Omar Salem", "Mona Al-Saud"), (detail.AssigneeTeam!.Name, detail.SuggestedAssignee!.Name, detail.Requester!.Name));
        Assert.Equal(ActivityKind.Forwarded, (await ActivityAsync(_cast.Mona, suggested))[0].Kind);
    }

    [Fact]
    public async Task A_Forward_goes_to_another_team_that_exists()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AlreadyInThatIntake, () => ForwardAsync(_cast.Lina, (_task, _cast.EngineeringId)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => ForwardAsync(_cast.Lina, (_task, TestWorkspace.UNKNOWN_ID)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Intake(_cast.Lina).ForwardAsync(new SendToTeamForm { TaskId = _task }, Ct));
    }

    [Fact]
    public async Task A_member_claims_from_the_Intake_of_a_team_that_allows_claiming()
    {
        Assert.False((await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).Triage.CanClaim);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClaimNotAllowed, () => Intake(_cast.Omar).ClaimAsync(_task, Ct));
        await _cast.Workspace.AllowClaimingAsync(_cast.EngineeringId);
        Assert.True((await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).Triage.CanClaim);

        await Intake(_cast.Omar).ClaimAsync(_task, Ct);

        Assert.Equal("Omar Salem", (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Name);
        Assert.Empty(await WaitingAsync(_cast.EngineeringId));
        ActivityView entry = (await ActivityAsync(_cast.Mona, _task))[0];
        Assert.Equal((ActivityKind.Assigned, "Omar Salem", "Omar Salem"), (entry.Kind, entry.Actor.Name, entry.Target!.Name));
        Assert.Empty(await Inbox(_cast.Omar).GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Fact]
    public async Task A_member_gives_an_Intake_item_to_nobody_but_may_send_it_to_another_team()
    {
        await _cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _cast.Omar.Id, Role = TeamRole.Member }, Ct);
        TestWorkspace.Member dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Member));

        Assert.Empty(await _cast.Omar.Tasks.GetAssignableAsync(_task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => _cast.Omar.AssignAsync(_task, _cast.Omar.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => _cast.Omar.AssignAsync(_task, _cast.Lina.Id));
        await _cast.Omar.AssignAsync(_task, dana.Id);

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Design", null, "Dana Omar"), (detail.AssigneeTeam!.Name, detail.Assignee?.Name, detail.SuggestedAssignee!.Name));
    }

    [Fact]
    public async Task Claiming_is_for_members_of_the_team_itself()
    {
        await _cast.Workspace.AllowClaimingAsync(_cast.EngineeringId);
        TestWorkspace.Member gus = await _cast.Workspace.AddPersonToAsync("Gus Farouk", (_cast.EngineeringId, TeamRole.Guest));

        foreach (TestWorkspace.Member member in new[] { _cast.Mona, gus, _cast.Lina })
        {
            Assert.False((await member.Tasks.GetTaskAsync(_task, Ct)).Triage.CanClaim);
            await TestWorkspace.AssertRefusedAsync(Refusal.ClaimNotAllowed, () => Intake(member).ClaimAsync(_task, Ct));
        }
    }

    [Fact]
    public async Task Two_claims_at_the_same_time_give_the_task_to_one()
    {
        await _cast.Workspace.AllowClaimingAsync(_cast.EngineeringId);
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (_cast.EngineeringId, TeamRole.Member));

        for (int round = 0; round < 5; round++)
        {
            long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Frame {round}");
            await _cast.Mona.AssignTeamAsync(task, _cast.EngineeringId);

            Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Intake(_cast.Omar).ClaimAsync(task, Ct)), TestWorkspace.OutcomeAsync(() => Intake(sara).ClaimAsync(task, Ct)));

            Assert.Equal([null, Refusal.NotInIntake], outcomes.Order());
            Assert.Single(await ActivityAsync(_cast.Mona, task), entry => entry.Kind == ActivityKind.Assigned);
        }
    }

    [Fact]
    public async Task A_Decline_and_a_Forward_at_the_same_time_act_once()
    {
        for (int round = 0; round < 5; round++)
        {
            long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Frame {round}");
            await _cast.Mona.AssignTeamAsync(task, _cast.EngineeringId);

            Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => DeclineAsync(_cast.Lina, (task, "No"))), TestWorkspace.OutcomeAsync(() => ForwardAsync(_cast.Lina, (task, _design))));

            Assert.Single(outcomes, outcome => outcome is null);
        }
    }

    [Fact]
    public async Task A_question_that_mentions_the_Requester_tells_them_once()
    {
        await AskAsync(_cast.Lina, $"[Mona](hasana:person/{_cast.Mona.Id}) which hero?");

        Assert.Equal(NoticeKind.QuestionAsked, Assert.Single(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Kind);
        Assert.Empty(await Inbox(_cast.Mona).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_task_reopened_while_it_is_declined_waits_in_the_Intake_unless_it_is_Rejected()
    {
        for (int round = 0; round < 10; round++)
        {
            long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Frame {round}");
            await _cast.Mona.AssignTeamAsync(task, _cast.EngineeringId);

            await Task.WhenAll(DeclineAsync(_cast.Lina, (task, "No")), _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct));

            bool isRejected = (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status == WorkStatus.Rejected;
            Assert.Equal(!isRejected, (await WaitingAsync(_cast.EngineeringId)).Contains(task));
        }
    }

    private IIntakeService Intake(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IIntakeService>(member.Browser);

    private IInboxService Inbox(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IInboxService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(TestWorkspace.Member member, long taskId) =>
        _cast.Workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(taskId, Ct);

    private async Task<IEnumerable<long>> WaitingAsync(long teamId) =>
        (await Intake(_cast.Mona).GetIntakeAsync(new IntakeQuery { TeamId = teamId }, Ct))[0].Tasks.Select(row => row.Id).ToList();

    private Task<IReadOnlyList<SearchSuggestion>> FindOriginalsAsync(TestWorkspace.Member member, string text) =>
        Intake(member).FindOriginalsAsync(new LinkableQuery { TaskId = _task, Text = text }, Ct);

    private Task AskAsync(TestWorkspace.Member member, string question) =>
        Intake(member).AskRequesterAsync(new AskRequesterForm { TaskId = _task, Question = question }, Ct);

    private Task DeclineAsync(TestWorkspace.Member member, (long TaskId, string Reason) decline) =>
        Intake(member).DeclineAsync(new DeclineForm { TaskId = decline.TaskId, Reason = decline.Reason }, Ct);

    private Task MergeAsync(TestWorkspace.Member member, (long TaskId, long OriginalId) merge) =>
        Intake(member).MergeAsync(new MergeDuplicateForm { TaskId = merge.TaskId, OriginalId = merge.OriginalId }, Ct);

    private Task ForwardAsync(TestWorkspace.Member member, (long TaskId, long TeamId) forward) =>
        Intake(member).ForwardAsync(new SendToTeamForm { TaskId = forward.TaskId, TeamId = forward.TeamId }, Ct);
}
