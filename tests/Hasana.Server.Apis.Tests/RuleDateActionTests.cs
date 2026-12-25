using Hasana.Application.Activity;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The dates a Rule sets, moves and clears. The cast starts on Tuesday 8 December 2026 and works from Sunday to Thursday.</summary>
public sealed class RuleDateActionTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Fact]
    public async Task A_date_is_set_and_moved_in_days_or_working_days_from_the_day_the_rule_runs_or_another_date()
    {
        await Rules.MakeAsync(("Plan", RuleCast.Added),
            RuleCast.SetDate(RuleDate.Requested, new RuleDay(3, RuleDayUnit.WorkingDays)),
            RuleCast.SetDate(RuleDate.Due, (new RuleDay(-1, RuleDayUnit.Days), RuleDate.Requested)),
            RuleCast.SetDate(RuleDate.Start, (new RuleDay(-2, RuleDayUnit.WorkingDays), RuleDate.Due)),
            RuleCast.SetDate(RuleDate.Requested, (new RuleDay(2, RuleDayUnit.Days), RuleDate.Requested)));

        long task = await AddAsync("Sketch");

        Assert.Equal((Day(15), Day(12), Day(9)), await DatesAsync(task));
    }

    [Fact]
    public async Task Each_date_is_cleared()
    {
        await Rules.MakeAsync(("Clear", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.ClearDate(RuleDate.Start), RuleCast.ClearDate(RuleDate.Due), RuleCast.ClearDate(RuleDate.Requested));
        long task = await DatedAsync((15, 13));
        await Cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = Day(16) }, Ct);

        await Rules.StartAsync(task);

        Assert.Equal((null, null, null), await DatesAsync(task));
    }

    [Fact]
    public async Task A_task_of_another_team_keeps_its_dates_and_one_of_no_team_does_not()
    {
        long rule = await Rules.MakeAsync(("Plan", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.SetDate(RuleDate.Due, new RuleDay(1, RuleDayUnit.Days)));
        long theirs = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Theirs");
        await Cast.Lina.AssignAsync(theirs, Cast.Lina.Id);
        long ours = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Ours");

        await Rules.StartAsync(theirs);
        Assert.Equal([Refusal.DueDateNotAllowed], await Rules.SkippedAsync(rule));
        Assert.Null((await DatesAsync(theirs)).Due);

        await Rules.StartAsync(ours);
        Assert.Equal(Day(9), (await DatesAsync(ours)).Due);
    }

    [Fact]
    public async Task Moving_the_due_date_later_counts_as_a_push_by_the_rule_tells_the_Requester_and_shifts_dependents()
    {
        await Rules.MakeAsync(("Extend", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.SetDate(RuleDate.Due, (new RuleDay(2, RuleDayUnit.Days), RuleDate.Due)));
        await Cast.Mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = Cast.ProjectId, ShiftMode = ShiftMode.MaintainBuffer }, Ct);
        long task = await RequestedByLinaAsync();
        long next = await DatedAsync((16, 16), "Ink");
        await Cast.Workspace.Server.Api<IDependencyService>(Cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = next, OtherTaskId = task }, Ct);

        await Rules.StartAsync(task);

        TaskDetail moved = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((Day(17), 1), (moved.DueDate, moved.PushCount));
        ActivityView entry = (await Rules.HistoryAsync(Cast.Mona, task)).First(item => item.Kind == ActivityKind.DueDateChanged);
        Assert.Equal((ActorKind.Rule, "Extend"), (entry.Actor.Kind, entry.Actor.Name));
        Assert.Contains(await Rules.InboxAsync(Cast.Lina, task), row => row.Item.Actor.Name == "Extend");
        Assert.True((await DatesAsync(next)).Due > Day(16));
    }

    [Fact]
    public async Task The_name_of_the_rule_that_pushed_a_date_is_hidden_from_those_who_may_not_read_its_project()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(secret),
            Name = "Extend",
            Trigger = RuleCast.Gets(WorkStatus.InProgress),
            Actions = [RuleCast.SetDate(RuleDate.Due, (new RuleDay(2, RuleDayUnit.Days), RuleDate.Due))],
        });
        long task = await DatedAsync((15, null));
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);

        await Rules.StartAsync(task);

        ActivityView entry = (await Rules.HistoryAsync(Cast.Omar, task)).First(item => item.Kind == ActivityKind.DueDateChanged);
        Assert.Equal((ActorKind.Rule, false, string.Empty), (entry.Actor.Kind, entry.Actor.IsNamed, entry.Actor.Name));
    }

    [Fact]
    public async Task The_rules_of_the_dates_hold_and_a_missing_date_to_count_from_is_noted()
    {
        long rule = await Rules.MakeAsync(("Plan", RuleCast.Gets(WorkStatus.InProgress)),
            RuleCast.SetDate(RuleDate.Start, RuleDay.ON_THE_DATE),
            RuleCast.SetDate(RuleDate.Due, (new RuleDay(3, RuleDayUnit.Days), RuleDate.Requested)),
            RuleCast.SetDate(RuleDate.Due, (new RuleDay(3, RuleDayUnit.Days), RuleDate.Due)));
        long bare = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Bare");

        await Rules.StartAsync(bare);
        Assert.Equal([Refusal.StartDateNeedsDueDate, Refusal.RuleDateMissing, Refusal.RuleDateMissing], await Rules.SkippedAsync(rule));

        long milestone = await DatedAsync((15, null));
        await Cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await Rules.StartAsync(milestone);
        Assert.Equal([Refusal.StartDateNotOnMilestone, Refusal.RuleDateMissing, null], await Rules.SkippedAsync(rule));
        Assert.Equal((Day(18), 0), ((await DatesAsync(milestone)).Due, (await Cast.Mona.Tasks.GetTaskAsync(milestone, Ct)).PushCount));
    }

    [Fact]
    public async Task A_paused_due_date_moves_as_by_hand_and_a_closed_task_keeps_its_dates()
    {
        long rule = await Rules.MakeAsync(("Extend", RuleCast.MovedAnywhere), RuleCast.SetDate(RuleDate.Due, (new RuleDay(2, RuleDayUnit.Days), RuleDate.Due)));
        long section = await Rules.AddSectionAsync("Later");
        long paused = await DatedAsync((15, null));
        await Cast.Workspace.PauseAsync(paused);
        await Rules.MoveAsync(paused, section);
        Assert.Equal([null], await Rules.SkippedAsync(rule));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.NotNull((await db.DueDatePauses.SingleAsync(pause => pause.TaskId == paused, Ct)).DueDateChangedAt);

        long closed = await DatedAsync((15, null), "Closed");
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);
        await Rules.MoveAsync(closed, section);
        Assert.Equal([Refusal.ClosedTaskDatesNotChanged], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_member_still_may_not_change_the_dates_the_rule_of_their_project_changes()
    {
        await Rules.MakeAsync(("Plan", RuleCast.Added), RuleCast.SetDate(RuleDate.Due, new RuleDay(1, RuleDayUnit.Days)));
        long task = await AddAsync("Sketch");
        Assert.Equal(Day(9), (await DatesAsync(task)).Due);

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, Day(20)), Ct));
    }

    [Fact]
    public async Task A_rule_that_moves_the_date_it_waits_for_does_the_rest_and_starts_again_only_for_a_date_somebody_else_set()
    {
        await Rules.MakeAsync(("Extend", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)), RuleCast.SetDate(RuleDate.Due, (new RuleDay(1, RuleDayUnit.Days), RuleDate.Due)), RuleCast.Say("Extended"));
        long task = await DatedAsync((9, null));

        await ComeAsync(9);
        Assert.Equal((Day(10), 1), ((await DatesAsync(task)).Due, await CountCommentsAsync(task)));

        await ComeAsync(10);
        Assert.Equal((Day(10), 1), ((await DatesAsync(task)).Due, await CountCommentsAsync(task)));

        await Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, Day(13)), Ct);
        await ComeAsync(13);
        Assert.Equal((Day(14), 2), ((await DatesAsync(task)).Due, await CountCommentsAsync(task)));
    }

    [Theory]
    [InlineData(RuleDate.Due, 0, false)]
    [InlineData(RuleDate.Due, 1, false)]
    [InlineData(RuleDate.Due, 0, true)]
    [InlineData(RuleDate.Due, 1, true)]
    [InlineData(RuleDate.Requested, 0, false)]
    [InlineData(RuleDate.Requested, 1, true)]
    public async Task A_rule_starts_for_no_date_of_a_task_it_made_until_somebody_moves_it(RuleDate date, int dueAfter, bool isSubtask)
    {
        RuleNewTaskForm copy = new() { Name = "Copy", TeamId = date == RuleDate.Requested ? Cast.StudioId : null, Due = new RuleDay(dueAfter, RuleDayUnit.Days) };
        await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Copy",
            Trigger = RuleCast.Comes(date, RuleDay.ON_THE_DATE),
            CanRunOnSubtasks = isSubtask,
            Actions = [isSubtask ? RuleCast.AddSubtasks(copy) : RuleCast.CreateIn(Cast.ProjectId, copy)],
        });
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        if (isSubtask)
            task = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Part" }, Ct);

        await SetAsync(date, (task, 9));
        await ComeAsync(9);
        long made = Assert.Single(await ReadCopiesAsync());
        await CheckAsync();
        await ComeAsync(10);
        Assert.Equal([made], await ReadCopiesAsync());

        await SetAsync(date, (made, 13));
        await ComeAsync(13);
        Assert.Equal(2, (await ReadCopiesAsync()).Count);
    }

    [Theory]
    [InlineData(RuleDate.Due, false)]
    [InlineData(RuleDate.Due, true)]
    [InlineData(RuleDate.Requested, false)]
    [InlineData(RuleDate.Requested, true)]
    public async Task Two_rules_that_make_tasks_for_each_other_stop_until_somebody_moves_a_date(RuleDate other, bool isSubtask)
    {
        await MakeCopierAsync((RuleDate.Due, other), isSubtask);
        await MakeCopierAsync((other, RuleDate.Due), isSubtask);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        if (isSubtask)
            task = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Part" }, Ct);

        await SetAsync(RuleDate.Due, (task, 9));
        await ComeAsync(9);
        await CheckAsync();
        IReadOnlyList<long> made = await ReadCopiesAsync();
        Assert.Equal(other == RuleDate.Due ? 4 : 2, made.Count);
        await CheckAsync();
        await ComeAsync(10);
        Assert.Equal(made.Order(), (await ReadCopiesAsync()).Order());

        await SetAsync(RuleDate.Due, (made.Max(), 13));
        await ComeAsync(13);
        Assert.True((await ReadCopiesAsync()).Count > made.Count);
    }

    [Fact]
    public async Task Two_rules_that_move_dates_for_each_other_stop_until_somebody_moves_one()
    {
        await Rules.MakeAsync(("Ask", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)), RuleCast.SetDate(RuleDate.Requested, new RuleDay(1, RuleDayUnit.Days)));
        await Rules.MakeAsync(("Plan", RuleCast.Comes(RuleDate.Requested, RuleDay.ON_THE_DATE)), RuleCast.SetDate(RuleDate.Due, new RuleDay(1, RuleDayUnit.Days)));
        long task = await DatedAsync((9, null));

        for (int day = 9; day <= 13; day++)
            await ComeAsync(day);

        Assert.Equal((Day(10), Day(11), null), await DatesAsync(task));

        await SetAsync(RuleDate.Due, (task, 14));
        await ComeAsync(14);
        Assert.Equal(Day(15), (await DatesAsync(task)).Requested);
    }

    [Fact]
    public async Task A_rule_that_ran_on_a_task_but_did_not_make_the_next_one_starts_there_too()
    {
        await Rules.MakeAsync(("Remind", RuleCast.Comes(RuleDate.Due, new RuleDay(-1, RuleDayUnit.Days))), RuleCast.Say("Due tomorrow"));
        await Rules.MakeAsync(("Follow up", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)),
            RuleCast.CreateIn(Cast.ProjectId, new RuleNewTaskForm { Name = "Copy", Due = new RuleDay(4, RuleDayUnit.Days) }));
        long task = await DatedAsync((10, null));

        await ComeAsync(9);
        await ComeAsync(10);
        long made = Assert.Single(await ReadCopiesAsync());
        await ComeAsync(13);

        Assert.Equal((1, 1), (await CountCommentsAsync(task), await CountCommentsAsync(made)));
    }

    [Fact]
    public async Task A_rule_a_change_starts_does_not_run_again_for_a_date_it_led_to()
    {
        await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Plan",
            Trigger = RuleCast.Added,
            CanBeSetOffByRules = true,
            Actions = [RuleCast.SetDate(RuleDate.Due, new RuleDay(1, RuleDayUnit.Days)), RuleCast.Say("Planned")],
        });
        await Rules.MakeAsync(("Follow up", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)), RuleCast.CreateIn(Cast.ProjectId, new RuleNewTaskForm { Name = "Copy" }));
        await AddAsync("Sketch");

        await ComeAsync(9);

        Assert.Equal(0, await CountCommentsAsync(Assert.Single(await ReadCopiesAsync())));
    }

    [Fact]
    public async Task A_rule_does_not_start_for_a_due_date_its_own_assignment_took_from_the_requested_date()
    {
        await Rules.MakeAsync(("Pass on", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)),
            RuleCast.Say("Passed on"), RuleCast.SetDate(RuleDate.Requested, new RuleDay(1, RuleDayUnit.Days)), RuleCast.SendTo(Cast.ArtId), RuleCast.AssignTo(Cast.Mona));
        long task = await DatedAsync((9, null));

        await ComeAsync(9);
        Assert.Equal(Day(10), (await DatesAsync(task)).Due);
        await ComeAsync(10);
        Assert.Equal(1, await CountCommentsAsync(task));

        await SetAsync(RuleDate.Due, (task, 13));
        await ComeAsync(13);
        Assert.Equal(2, await CountCommentsAsync(task));
    }

    [Fact]
    public async Task A_rule_that_moved_the_date_it_waits_for_does_no_more_once_a_shift_moved_it_on()
    {
        await Cast.Mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = Cast.ProjectId, ShiftMode = ShiftMode.MaintainBuffer }, Ct);
        long section = await Rules.AddSectionAsync("Later");
        long blocking = await DatedAsync((9, 9), "Draw");
        long task = await DatedAsync((10, 10), "Ink");
        await Cast.Workspace.Server.Api<IDependencyService>(Cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = task, OtherTaskId = blocking }, Ct);
        Cast.MoveTo(Day(10));
        long rule = await Rules.MakeAsync(("Extend", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)),
            RuleCast.SetDate(RuleDate.Due, (new RuleDay(3, RuleDayUnit.Days), RuleDate.Due)), RuleCast.MoveTo(section), RuleCast.Say("Extended"));

        await using (await FailingWrites.OfMovesAsync(Cast))
        {
            await Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();
            await Rules.RunUntilFailedAsync(1);
            await Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(blocking, Day(16)), Ct);
        }

        Assert.Equal("Sami Nasser", (await Rules.HistoryAsync(Cast.Mona, task)).First(entry => entry.Kind == ActivityKind.DueDateShifted).Actor.Name);
        Assert.Equal([null, Refusal.RuleDateMoved, Refusal.RuleDateMoved], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_rule_started_for_a_date_does_the_rest_after_it_removed_the_task_from_its_project()
    {
        long archive = await Cast.Mona.CreateProjectAsync("Archive", Cast.ArtId);
        long rule = await Rules.MakeAsync(("Hand over", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)), RuleCast.AddTo(archive), RuleCast.RemoveFromProject(), RuleCast.Say("Moved"));
        long task = await DatedAsync((9, null));

        await ComeAsync(9);

        Assert.Equal([null, null, null], await Rules.SkippedAsync(rule));
        Assert.Equal(1, await CountCommentsAsync(task));
    }

    [Fact]
    public async Task An_action_that_counts_a_date_from_itself_by_nothing_or_too_far_is_incomplete()
    {
        await IncompleteAsync(RuleCast.SetDate(RuleDate.Due, (RuleDay.ON_THE_DATE, RuleDate.Due)));
        await IncompleteAsync(RuleCast.SetDate(RuleDate.Due, new RuleDay(RuleDay.MAX_COUNT + 1, RuleDayUnit.Days)));
        await IncompleteAsync(new RuleActionForm { Kind = RuleActionKind.SetDate, Date = RuleDate.Due });
        await IncompleteAsync(new RuleActionForm { Kind = RuleActionKind.ClearDate, Date = (RuleDate)9 });
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private Task IncompleteAsync(RuleActionForm action) => TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => Rules.MakeAsync(("Plan", RuleCast.Added), action));

    private async Task<(DateOnly? Requested, DateOnly? Due, DateOnly? Start)> DatesAsync(long taskId)
    {
        TaskDetail task = await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct);
        return (task.RequestedDate, task.DueDate, task.StartDate);
    }

    /// <summary>Has Sami give a new task of nobody's its dates in December.</summary>
    private async Task<long> DatedAsync((int Due, int? Start) days, string name = "Sketch")
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, name);
        await Cast.Sami.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = task, Due = new DateUpdate(Day(days.Due)), Start = days.Start is { } day ? new DateUpdate(Day(day)) : null }, Ct);
        return task;
    }

    /// <summary>A task due on the 15th that Lina asked the team for, and that Mona works on.</summary>
    private async Task<long> RequestedByLinaAsync()
    {
        long task = await Cast.Lina.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Lina.AssignTeamAsync(task, Cast.ArtId);
        await Cast.Sami.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = Cast.Mona.Id, DueDate = Day(15) }, Ct);
        return task;
    }

    /// <summary>Makes a Rule that, on the day of the awaited one of <paramref name="dates" />, makes a task called Copy whose given one is that day.</summary>
    private Task<long> MakeCopierAsync((RuleDate Awaited, RuleDate Given) dates, bool isSubtask)
    {
        RuleNewTaskForm copy = new() { Name = "Copy", TeamId = dates.Given == RuleDate.Requested ? Cast.StudioId : null, Due = RuleDay.ON_THE_DATE };
        return Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Copy",
            Trigger = RuleCast.Comes(dates.Awaited, RuleDay.ON_THE_DATE),
            CanRunOnSubtasks = isSubtask,
            Actions = [isSubtask ? RuleCast.AddSubtasks(copy) : RuleCast.CreateIn(Cast.ProjectId, copy)],
        });
    }

    private async Task ComeAsync(int day)
    {
        Cast.MoveTo(Day(day));
        await CheckAsync();
    }

    private async Task CheckAsync()
    {
        await Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();
        await Rules.RunAsync();
    }

    /// <summary>Sets a date of a task to a day of December.</summary>
    private Task SetAsync(RuleDate date, (long TaskId, int Day) change) => date == RuleDate.Requested
        ? Cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = change.TaskId, Date = Day(change.Day) }, Ct)
        : Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(change.TaskId, Day(change.Day)), Ct);

    /// <summary>The ids of the tasks called Copy.</summary>
    private async Task<IReadOnlyList<long>> ReadCopiesAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Tasks.Where(task => task.Name == "Copy").Select(task => task.Id).ToListAsync(Ct);
    }

    private async Task<int> CountCommentsAsync(long taskId)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Comments.CountAsync(comment => comment.TaskId == taskId, Ct);
    }
}
