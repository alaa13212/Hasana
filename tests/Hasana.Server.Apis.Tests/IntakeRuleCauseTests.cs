using Hasana.Application.Refusals;
using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Intake;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Rules of Intakes do about each other's changes and about those people make meanwhile.</summary>
public sealed class IntakeRuleCauseTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    private static RuleTriggerForm Overdue => new() { Kind = RuleTriggerKind.TriageTargetPassed };

    [Fact]
    public async Task Two_Intakes_that_Forward_to_each_other_when_the_target_passes_send_a_task_there_and_back_once()
    {
        long there = await MakeOverdueAsync((Cast.ArtId, true), RuleCast.ForwardTo(Cast.StudioId));
        long back = await MakeOverdueAsync((Cast.StudioId, true), RuleCast.ForwardTo(Cast.ArtId));
        long task = await Rules.LandAsync("Sketch");

        await PassTargetAsync(times: 5);

        Assert.Equal((1, 1), (await CountRunsAsync(there), await CountRunsAsync(back)));
        Assert.Equal("Art", (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam?.Name);
        Assert.Equal(2, (await Rules.HistoryAsync(Cast.Mona, task)).Count(entry => entry.Kind == ActivityKind.Forwarded));
    }

    [Fact]
    public async Task A_task_a_rule_brought_passes_the_target_without_starting_a_rule_others_may_not_set_off()
    {
        await Rules.MakeAsync(("Send", RuleCast.Added), RuleCast.SendTo(Cast.ArtId));
        long closed = await MakeOverdueAsync((Cast.ArtId, false), RuleCast.Say("Closed"));
        long open = await MakeOverdueAsync((Cast.ArtId, true), RuleCast.Say("Open"));
        long task = await AddAsync("Sketch");

        await PassTargetAsync();
        Assert.Equal((0, 1), (await CountRunsAsync(closed), await CountRunsAsync(open)));

        IIntakeService intake = Cast.Workspace.Server.Api<IIntakeService>(Cast.Lina.Browser);
        await intake.ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = Cast.StudioId }, Ct);
        await intake.ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = Cast.ArtId }, Ct);
        await PassTargetAsync();
        Assert.Equal((1, 2), (await CountRunsAsync(closed), await CountRunsAsync(open)));
    }

    [Fact]
    public async Task A_task_an_undo_puts_back_was_still_brought_by_the_rule()
    {
        await Rules.MakeAsync(("Send", RuleCast.Added), RuleCast.SendTo(Cast.ArtId));
        long closed = await MakeOverdueAsync((Cast.ArtId, false), RuleCast.Say("Closed"));
        long task = await AddAsync("Sketch");
        AssignmentChangeResult forwarded = await Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.StudioId }, Ct);
        await Cast.Lina.Undo.UndoAsync(forwarded.UndoToken!.Value, Ct);

        await PassTargetAsync();

        Assert.Equal(0, await CountRunsAsync(closed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_task_someone_takes_out_in_the_middle_of_a_run_is_theirs(bool isDeclined)
    {
        long urgent = await Rules.AddTagToProjectAsync("Urgent");
        long rule = await Rules.MakeInIntakeAsync(("Sort", RuleCast.Lands()), RuleCast.Say("Seen"), RuleCast.AddTag(urgent), RuleCast.AssignTo(Cast.Dina));

        long task = await BreakOffAsync(task => isDeclined
            ? Cast.Workspace.Server.Api<IIntakeService>(Cast.Dina.Browser).DeclineAsync(new DeclineForm { TaskId = task, Reason = "No" }, Ct)
            : Cast.Dina.AssignAsync(task, Cast.Mona.Id));

        Assert.Equal([null, Refusal.NotInIntake, Refusal.NotInIntake], await Rules.SkippedAsync(rule));
        TaskDetail left = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(isDeclined ? (WorkStatus.Rejected, null) : (WorkStatus.ToDo, "Mona Al-Saud"), (left.Status, left.Assignee?.Name));
    }

    [Fact]
    public async Task A_run_that_took_the_task_out_itself_goes_on_after_it_broke_off()
    {
        long urgent = await Rules.AddTagToProjectAsync("Urgent");
        long rule = await Rules.MakeInIntakeAsync(("Sort", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina), RuleCast.AddTag(urgent), RuleCast.Say("Over to you"));

        await BreakOffAsync(_ => Task.CompletedTask);

        Assert.Equal([null, null, null], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_question_a_rule_asked_because_of_an_assignment_does_not_hold_up_its_undo()
    {
        await Rules.MakeInIntakeAsync(("Ask", RuleCast.Lands()), RuleCast.Ask("Which size?"));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignTeamAsync(task, Cast.StudioId);
        AssignmentChangeResult sent = await Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.ArtId }, Ct);
        await Rules.RunAsync();

        await Cast.Lina.Undo.UndoAsync(sent.UndoToken!.Value, Ct);

        Assert.Equal("Studio", (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam?.Name);
        ICommentService comments = Cast.Workspace.Server.Api<ICommentService>(Cast.Mona.Browser);
        Assert.Contains("Which size?", Assert.Single(await comments.GetCommentsAsync(task, Ct)).BodyHtml, StringComparison.Ordinal);
        await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Large" }, Ct);
        Assert.Contains(await Rules.InboxAsync(Cast.Dina, task), row => row.Item.Kind == NoticeKind.QuestionAnswered);
    }

    [Fact]
    public async Task Undoing_the_assignment_that_made_the_Requester_ends_the_question_a_rule_asked_them()
    {
        await Rules.MakeInIntakeAsync(("Ask", RuleCast.Lands()), RuleCast.Ask("Which size?"));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        AssignmentChangeResult sent = await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.ArtId }, Ct);
        await Rules.RunAsync();

        await Cast.Mona.Undo.UndoAsync(sent.UndoToken!.Value, Ct);

        Assert.Null((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam);
        await Cast.Workspace.Server.Api<ICommentService>(Cast.Mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Large" }, Ct);
        Assert.DoesNotContain(await Rules.InboxAsync(Cast.Dina, task), row => row.Item.Kind == NoticeKind.QuestionAnswered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_question_that_does_not_go_back_to_the_assignment_holds_up_its_undo(bool isOfRule)
    {
        long urgent = await Rules.AddTagToProjectAsync("Urgent");
        await Rules.MakeInIntakeAsync(("Ask", new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded, Choice = RuleTriggerChoice.Chosen, TagId = urgent }), RuleCast.Ask("Which size?"));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        AssignmentChangeResult sent = await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.ArtId }, Ct);

        if (isOfRule)
            await Cast.Mona.Tags.AddTagAsync(new AddTagForm { TaskId = task, TagId = urgent }, Ct);
        else
            await Cast.Workspace.Server.Api<IIntakeService>(Cast.Dina.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "When?" }, Ct);

        await Rules.RunAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => Cast.Mona.Undo.UndoAsync(sent.UndoToken!.Value, Ct));
    }

    /// <summary>Lands a task whose Rules break off at their first Tag, does <paramref name="meanwhile" /> with it, and lets Tags work again.</summary>
    private async Task<long> BreakOffAsync(Func<long, Task> meanwhile)
    {
        await using FailingWrites failing = await FailingWrites.OfTagsAsync(Cast);
        long task = await Rules.LandAsync("Sketch");
        await Rules.RunUntilFailedAsync(1);
        await meanwhile(task);
        return task;
    }

    /// <summary>Has Lina make a Rule that waits for the Triage target of a team's Intake.</summary>
    private Task<long> MakeOverdueAsync((long TeamId, bool CanBeSetOff) rule, RuleActionForm action)
    {
        RuleForm form = Rules.InIntake(($"Overdue {action.Comment}", Overdue), action);
        form.Holder = RuleHolder.OfIntake(rule.TeamId);
        form.CanBeSetOffByRules = rule.CanBeSetOff;
        return Rules.MakeAsync(Cast.Lina, form);
    }

    /// <summary>Lets the Triage target pass and the Rules run, checking <paramref name="times" /> times.</summary>
    private async Task PassTargetAsync(int times = 1)
    {
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(6));
        for (int check = 0; check < times; check++)
        {
            await Cast.Workspace.Server.RunCheckAsync<TriageReminderWorker>();
            await Rules.RunAsync();
        }
    }

    private async Task<int> CountRunsAsync(long ruleId) => (await Rules.Of(Cast.Lina).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct)).Runs.Count;
}
