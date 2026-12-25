using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Rules of a team's Intake do to a waiting task and what they tell people.</summary>
public sealed class IntakeRuleActionTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    private static readonly DateOnly REQUESTED = DateOnly.FromDateTime(HasanaServer.START.Date).AddDays(30);

    [Fact]
    public async Task A_member_gets_the_task_at_once_due_on_the_Requested_date_and_only_they_are_told()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = REQUESTED }, Ct);
        await Rules.MakeInIntakeAsync(("To Dina", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina));

        await Cast.Mona.AssignTeamAsync(task, Cast.ArtId);
        await Rules.RunAsync();

        TaskDetail assigned = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("Dina Saleh", "Art", REQUESTED), (assigned.Assignee?.Name, assigned.AssigneeTeam?.Name, assigned.DueDate));
        (InboxQueue queue, InboxItemView told) = Assert.Single(await Rules.InboxAsync(Cast.Dina, task));
        Assert.Equal((InboxQueue.AssignedToMe, NoticeKind.Assigned, "To Dina"), (queue, told.Kind, told.Actor.Name));
        Assert.Empty(await Rules.InboxAsync(Cast.Sami, task));
    }

    [Fact]
    public async Task The_first_rule_that_takes_the_task_out_ends_it_once_its_own_actions_are_done()
    {
        await Rules.MakeInIntakeAsync(("Note", RuleCast.Lands()), RuleCast.Say("Seen"));
        long takes = await Rules.MakeInIntakeAsync(("To Dina", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina), RuleCast.Say("Over to you"));
        long left = await Rules.MakeInIntakeAsync(("To Mona", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));

        long task = await LandAsync("Sketch");

        Assert.Equal("Dina Saleh", (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Assignee?.Name);
        Assert.Equal([null, null], await Rules.SkippedAsync(takes));
        Assert.Empty((await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = left }, Ct)).Runs);
        Assert.Equal(["Note", "To Dina"], (await CommentsAsync(task)).Select(comment => comment.Author.Name));
    }

    [Fact]
    public async Task A_Forward_moves_the_task_to_the_other_Intake_and_the_rule_goes_on()
    {
        long rule = await Rules.MakeInIntakeAsync(("To Studio", RuleCast.Lands()), RuleCast.ForwardTo(Cast.StudioId), RuleCast.Say("Not ours"));

        long task = await LandAsync("Sketch");

        TaskDetail sent = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((null, "Studio"), (sent.Assignee?.Name, sent.AssigneeTeam?.Name));
        Assert.Contains(await Rules.HistoryAsync(Cast.Mona, task), entry => entry is { Kind: ActivityKind.Forwarded, Actor.Name: "To Studio" });
        Assert.Equal([null, null], await Rules.SkippedAsync(rule));
        Assert.Contains(await Rules.InboxAsync(Cast.Lina, task), row => row.Queue == InboxQueue.TeamIntake);
        Assert.Empty(await Rules.InboxAsync(Cast.Sami, task));
    }

    [Fact]
    public async Task A_question_waits_for_the_Requester_and_the_answer_is_told_to_the_lead_and_Dispatchers()
    {
        await Rules.MakeInIntakeAsync(("Ask", RuleCast.Lands()), RuleCast.Ask("Which size?"), RuleCast.Say("We asked"));
        long task = await LandAsync("Sketch");

        Assert.Contains(await Rules.InboxAsync(Cast.Mona, task), row => row is { Queue: InboxQueue.WaitingOnOthers, Item.Kind: NoticeKind.QuestionAsked, Item.Actor.Name: "Ask" });
        Assert.Contains(await Rules.HistoryAsync(Cast.Mona, task), entry => entry is { Kind: ActivityKind.AskedRequester, Actor.Kind: ActorKind.Rule });
        Assert.Contains("Which size?", (await CommentsAsync(task))[0].BodyHtml, StringComparison.Ordinal);

        await Cast.Workspace.Server.Api<ICommentService>(Cast.Mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Large" }, Ct);

        foreach (TestWorkspace.Member member in new[] { Cast.Sami, Cast.Dina })
            Assert.Contains(await Rules.InboxAsync(member, task), row => row.Item.Kind == NoticeKind.QuestionAnswered);
    }

    [Fact]
    public async Task A_question_without_a_Requester_is_skipped()
    {
        long asks = await Rules.MakeInIntakeAsync(("Ask", RuleCast.Lands()), RuleCast.Ask("Which size?"), RuleCast.AssignTo(Cast.Dina));
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");

        await Cast.Mona.ReturnAsync(task, "Too busy");

        Assert.Equal([Refusal.NoRequester, null], await Rules.SkippedAsync(asks));
    }

    [Fact]
    public async Task Fields_Tags_dates_Followers_and_a_project_of_the_team_are_set_on_the_waiting_task()
    {
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        long urgent = await Rules.AddTagToProjectAsync("Urgent");
        long queue = await Cast.Mona.CreateProjectAsync("Requests", Cast.ArtId);
        long rule = await Rules.MakeInIntakeAsync(("Sort", RuleCast.Lands()), RuleCast.AnswerField(notes, "New"), RuleCast.AddTag(urgent), RuleCast.SetDate(RuleDate.Due, new RuleDay(2, RuleDayUnit.Days)),
            RuleCast.Follow(RuleRoles.None, Cast.Omar), RuleCast.AddTo(queue));

        long task = await LandAsync("Sketch");

        Assert.Equal([null, null, null, null, null], await Rules.SkippedAsync(rule));
        TaskDetail sorted = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Contains(sorted.Homes, home => home.ProjectId == queue);
        Assert.Equal("Urgent", Assert.Single(sorted.Tags).Name);
        Assert.NotNull(sorted.DueDate);
        Assert.Null(sorted.Assignee);
    }

    [Fact]
    public async Task A_field_no_project_of_the_task_has_is_skipped()
    {
        long other = await Cast.Mona.CreateProjectAsync("Requests", Cast.ArtId);
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = other, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        long rule = await Rules.MakeInIntakeAsync(("Sort", RuleCast.Lands()), RuleCast.AnswerField(notes, "New"));

        await LandAsync("Sketch");

        Assert.Equal([Refusal.FieldNotOnTask], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_task_a_projects_rule_sent_is_left_alone_until_the_switch_is_on()
    {
        await Rules.MakeAsync(("Send", RuleCast.Added), RuleCast.SendTo(Cast.ArtId));
        RuleForm form = Rules.InIntake(("To Dina", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina));
        form.RuleId = await Rules.MakeAsync(Cast.Dina, form);
        Assert.Null((await Cast.Mona.Tasks.GetTaskAsync(await AddAsync("Sketch"), Ct)).Assignee);

        form.Version = (await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules[0].Version;
        form.CanBeSetOffByRules = true;
        await Rules.MakeAsync(Cast.Dina, form);

        Assert.Equal("Dina Saleh", (await Cast.Mona.Tasks.GetTaskAsync(await AddAsync("Ink"), Ct)).Assignee?.Name);
    }

    [Fact]
    public async Task A_task_that_passes_the_Triage_target_is_assigned()
    {
        await Rules.MakeInIntakeAsync(("Too long", new RuleTriggerForm { Kind = RuleTriggerKind.TriageTargetPassed }), RuleCast.AssignTo(Cast.Dina));
        long task = await LandAsync("Sketch");
        Assert.Null((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Assignee);

        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(6));
        for (int tries = 0; (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Assignee is null; tries++)
        {
            Assert.True(tries < 200, "The rule did not run");
            await Rules.RunAsync();
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }
    }

    [Fact]
    public async Task What_such_a_rule_tells_someone_is_one_row_under_the_Intake()
    {
        await Rules.MakeInIntakeAsync(("To Dina", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina));

        await LandAsync("Sketch");
        await LandAsync("Ink");

        IReadOnlyList<InboxItemView> items = await Cast.Workspace.Server.Api<IInboxService>(Cast.Dina.Browser).GetItemsAsync(InboxQueue.AssignedToMe, Ct);
        InboxGroupView group = Assert.Single(items.Select(item => item.Group).Distinct())!;
        Assert.Equal(2, group.Count);
        Assert.Contains("\u2068Art\u2069", group.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rules_comment_is_deleted_by_the_Dispatchers_and_not_by_a_member()
    {
        await Rules.MakeInIntakeAsync(("Note", RuleCast.Lands()), RuleCast.Say("Seen"));
        long comment = Assert.Single(await CommentsAsync(await LandAsync("Sketch"))).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => Cast.Workspace.Server.Api<ICommentService>(Cast.Omar.Browser).DeleteCommentAsync(comment, Ct));
        await Cast.Workspace.Server.Api<ICommentService>(Cast.Dina.Browser).DeleteCommentAsync(comment, Ct);
    }

    [Fact]
    public async Task A_rule_whose_member_left_the_team_needs_fixing_and_tells_the_lead_and_Dispatchers()
    {
        long rule = await Rules.MakeInIntakeAsync(("To Mona", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));

        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Mona.Id, Ct);
        await Rules.RunAsync();

        Assert.NotEqual(RuleHealth.Works, Assert.Single((await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules).Health);
        foreach (TestWorkspace.Member member in new[] { Cast.Sami, Cast.Dina })
        {
            IInboxService inbox = Cast.Workspace.Server.Api<IInboxService>(member.Browser);
            List<InboxItemView> items = [];
            foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
                items.AddRange(await inbox.GetItemsAsync(queue, Ct));

            InboxItemView told = Assert.Single(items, item => item.AboutRuleId == rule);
            Assert.Equal((Cast.ArtId, null), (told.TeamId, told.ProjectId));
        }
    }

    private async Task<long> LandAsync(string name)
    {
        long task = await Rules.LandAsync(name);
        await Rules.RunAsync();
        return task;
    }

    private Task<IReadOnlyList<CommentView>> CommentsAsync(long taskId) => Cast.Workspace.Server.Api<ICommentService>(Cast.Mona.Browser).GetCommentsAsync(taskId, Ct);
}
