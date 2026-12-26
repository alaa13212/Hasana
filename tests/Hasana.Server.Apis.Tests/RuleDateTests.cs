using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Import;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Rules that start on a day counted from a date of a task. The cast starts on Tuesday 8 December 2026 and works from Sunday to Thursday.</summary>
public sealed class RuleDateTests(PostgresContainer postgres) : RuleStartTestsBase(postgres)
{
    private static readonly RuleTriggerForm ON_DUE_DATE = RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE);

    [Theory]
    [InlineData(-3, RuleDayUnit.Days, 12)]
    [InlineData(-3, RuleDayUnit.WorkingDays, 10)]
    [InlineData(0, RuleDayUnit.Days, 15)]
    [InlineData(3, RuleDayUnit.Days, 18)]
    [InlineData(3, RuleDayUnit.WorkingDays, 20)]
    public async Task A_rule_starts_once_on_its_day_counted_from_the_date(int offset, RuleDayUnit unit, int day)
    {
        await MakeAsync("Remind", RuleCast.Comes(RuleDate.Due, new RuleDay(offset, unit)));
        await DueAsync(15);

        Assert.Empty(await CheckAsync(day - 1));
        Assert.Equal(["Remind"], await CheckAsync(day));
        Assert.Empty(await CheckAsync(day));
        Assert.Empty(await CheckAsync(day + 1));
    }

    [Fact]
    public async Task Each_date_of_a_task_starts_its_own_rules_and_a_date_is_waited_for_until_six_in_the_morning()
    {
        await MakeAsync("Start", RuleCast.Comes(RuleDate.Start, RuleDay.ON_THE_DATE));
        await MakeAsync("Requested", RuleCast.Comes(RuleDate.Requested, RuleDay.ON_THE_DATE));
        await MakeAsync("Due", ON_DUE_DATE);
        await Cast.Sami.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = SketchId, Due = new DateUpdate(Day(15)), Start = new DateUpdate(Day(13)) }, Ct);
        await Cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = SketchId, Date = Day(14) }, Ct);

        Cast.Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 13, 2, 59, 0, TimeSpan.Zero));
        Assert.Empty(await CheckAsync());
        Cast.Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 13, 3, 0, 0, TimeSpan.Zero));
        Assert.Equal(["Start"], await CheckAsync());
        Assert.Equal(["Requested"], await CheckAsync(14));
        Assert.Equal(["Due"], await CheckAsync(15));
    }

    [Fact]
    public async Task A_moved_date_starts_the_rule_again_and_the_same_date_never_does()
    {
        await MakeAsync("Remind", ON_DUE_DATE);
        await DueAsync(10);
        Assert.Equal(["Remind"], await CheckAsync(10));

        await DueAsync(13);
        await DueAsync(10);
        Assert.Empty(await CheckAsync(10));
        await DueAsync(13);
        Assert.Equal(["Remind"], await CheckAsync(13));
    }

    [Fact]
    public async Task A_day_that_passed_before_the_rule_was_saved_or_before_the_date_was_set_starts_nothing()
    {
        await DueAsync(9);
        Assert.Empty(await CheckAsync());
        Cast.MoveTo(Day(10));
        await MakeAsync("Remind", ON_DUE_DATE);
        Assert.Empty(await CheckAsync());

        Cast.MoveTo(Day(13));
        await DueAsync(12);
        Assert.Empty(await CheckAsync());

        await DueAsync(13);
        Assert.Equal(["Remind"], await CheckAsync());
    }

    [Fact]
    public async Task A_day_that_passed_while_the_task_was_closed_starts_nothing_until_the_date_moves()
    {
        await MakeAsync("Remind", ON_DUE_DATE);
        await DueAsync(10);
        await SetAsync(WorkStatus.Done);
        Assert.Empty(await CheckAsync(10));

        Cast.MoveTo(Day(13));
        await SetAsync(WorkStatus.ToDo);
        Assert.Empty(await CheckAsync());
        await DueAsync(14);
        Assert.Equal(["Remind"], await CheckAsync(14));
    }

    [Fact]
    public async Task A_day_that_passed_while_the_rule_was_off_or_the_project_completed_starts_nothing()
    {
        long rule = await MakeAsync("Remind", ON_DUE_DATE);
        long later = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Later");
        await DueAsync(9);
        await DueAsync(13, later);
        Assert.Empty(await CheckAsync());

        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = rule }, Ct);
        Cast.MoveTo(Day(10));
        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = rule, IsOn = true }, Ct);
        Assert.Empty(await CheckAsync());

        await CompleteProjectAsync();
        Cast.MoveTo(Day(14));
        await Cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = Cast.ProjectId }, Ct);
        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task A_day_that_passed_before_the_task_was_added_to_the_project_starts_nothing()
    {
        long other = await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId);
        await MakeAsync("Remind", ON_DUE_DATE);
        await Rules.MakeAsync(Cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(other), Name = "Elsewhere", Trigger = ON_DUE_DATE, Actions = [RuleCast.Set(WorkStatus.InProgress)] });
        long task = await Cast.Mona.QuickAddOwnAsync(other, "Shared");
        await DueAsync(10, task);
        Assert.Empty(await CheckAsync());

        Cast.MoveTo(Day(13));
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = Cast.ProjectId }, Ct);

        Assert.Equal(["Elsewhere"], await CheckAsync());
    }

    [Fact]
    public async Task Days_missed_while_no_server_ran_are_caught_up_once_by_two_servers_at_once()
    {
        await MakeAsync("Remind", ON_DUE_DATE);
        await DueAsync(10);
        Assert.Empty(await CheckAsync(9));

        Cast.MoveTo(Day(17));
        HasanaServer second = Cast.Workspace.AddServer(HasanaServer.WebOnly);
        second.Clock.SetUtcNow(Cast.Workspace.Server.Clock.GetUtcNow());
        await Task.WhenAll(Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>(), ActivatorUtilities.CreateInstance<RuleDateWorker>(second.Services).CheckOnceAsync(Ct));

        Assert.Equal(["Remind"], await Rules.TakeWaitingAsync());
        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task A_due_date_is_not_reached_while_it_is_paused_and_the_moved_date_starts_the_rule()
    {
        await MakeAsync("Remind", ON_DUE_DATE);
        await DueAsync(10);
        await Cast.Mona.RequestApprovalAsync(SketchId, Cast.Sami);
        Assert.Empty(await CheckAsync(10));

        Cast.MoveTo(Day(13));
        VerdictForm sentBack = new()
        {
            TaskId = SketchId,
            DeliverableId = await Cast.Sami.FirstDeliverableIdAsync(SketchId),
            Round = 1,
            Verdict = Verdict.RequestChanges,
            Comment = "Look again",
        };
        await Cast.Sami.Reviews.GiveVerdictAsync(sentBack, Ct);

        Assert.Equal(Day(15), (await Cast.Mona.Tasks.GetTaskAsync(SketchId, Ct)).DueDate);
        Assert.Empty(await CheckAsync());
        Assert.Equal(["Remind"], await CheckAsync(15));
    }

    [Fact]
    public async Task Another_work_week_or_time_zone_repeats_no_run_already_made()
    {
        await MakeAsync("Remind", RuleCast.Comes(RuleDate.Due, new RuleDay(1, RuleDayUnit.WorkingDays)));
        await MakeAsync("Same day", RuleCast.Comes(RuleDate.Due, new RuleDay(3, RuleDayUnit.Days)));
        await DueAsync(10);
        Assert.Equal(["Remind", "Same day"], await CheckAsync(13));

        await ChangeOrganisationAsync(organisation => organisation.WorkWeek = [DayOfWeek.Monday, DayOfWeek.Tuesday]);
        Assert.Empty(await CheckAsync(14));
        await ChangeOrganisationAsync(organisation => organisation.TimeZone = "America/Los_Angeles");
        Assert.Empty(await CheckAsync());
        Assert.Empty(await CheckAsync(14));
    }

    [Fact]
    public async Task An_imported_task_starts_the_rule_for_a_date_that_comes_after_the_import_only()
    {
        await MakeAsync("Remind", ON_DUE_DATE);
        Assert.Empty(await CheckAsync());
        Cast.MoveTo(Day(10));
        DateTimeOffset now = Cast.Workspace.Server.Clock.GetUtcNow();
        ImportLoad load = new() { StartedById = Cast.Workspace.Admin.Id, StartedAt = now };
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            db.ImportLoads.Add(load);
            await db.SaveChangesAsync(Ct);
        }

        await using (AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IImportedWork>().AddAsync(new ImportAddition(load.Id, [Imported("Past", 9), Imported("Coming", 13)]), Ct);

        Assert.Empty(await CheckAsync());
        Assert.Equal(["Remind"], await CheckAsync(13));

        TaskItem Imported(string name, int due) => new()
        {
            ProjectId = Cast.ProjectId,
            Name = name,
            CreatedAt = now,
            DueDate = Day(due),
            Homes = [new TaskHome { ProjectId = Cast.ProjectId, Position = due }],
        };
    }

    [Fact]
    public async Task A_deleted_rule_starts_nothing_and_an_edited_day_starts_it_anew()
    {
        long rule = await MakeAsync("Remind", ON_DUE_DATE);
        await DueAsync(10);
        Assert.Equal(["Remind"], await CheckAsync(10));

        await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            RuleId = rule,
            Version = 1,
            Name = "Chase",
            Trigger = RuleCast.Comes(RuleDate.Due, new RuleDay(3, RuleDayUnit.Days)),
            Actions = [RuleCast.Set(WorkStatus.InProgress)],
        });
        Assert.Equal(["Chase"], await CheckAsync(13));

        await DueAsync(12);
        await Rules.Of(Cast.Mona).DeleteRuleAsync(rule, Ct);
        Assert.Empty(await CheckAsync(15));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.False(await db.RuleDateRuns.AnyAsync(Ct));
    }

    [Theory]
    [InlineData(Meanwhile.Nothing)]
    [InlineData(Meanwhile.TaskClosed)]
    [InlineData(Meanwhile.RuleSwitchedOff)]
    [InlineData(Meanwhile.RuleChanged)]
    [InlineData(Meanwhile.ProjectCompleted)]
    [InlineData(Meanwhile.DateMoved)]
    [InlineData(Meanwhile.DateMovedToOneThatStartedIt)]
    [InlineData(Meanwhile.DueDatePaused)]
    [InlineData(Meanwhile.TaskLeftTheProject)]
    public async Task A_rule_queued_for_a_date_leaves_the_task_alone_when_that_no_longer_stands_as_it_runs(Meanwhile meanwhile)
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long task = await Cast.Mona.QuickAddOwnAsync(await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId), "Shared");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = Cast.ProjectId }, Ct);
        await Rules.MakeAsync(("Remind", ON_DUE_DATE), RuleCast.MoveTo(doing), RuleCast.Set(WorkStatus.InProgress));
        await DueAsync(9, task);
        Assert.Equal(["Remind"], await CheckAsync(9));
        await DueAsync(10, task);
        Cast.MoveTo(Day(10));
        await Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();
        Assert.Equal(1, await Rules.CountWaitingAsync());

        await HappenAsync(meanwhile, task);
        await RunWaitingAsync();

        TaskDetail after = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        WorkStatus status = meanwhile switch
        {
            Meanwhile.Nothing => WorkStatus.InProgress,
            Meanwhile.TaskClosed => WorkStatus.Done,
            Meanwhile.DueDatePaused => WorkStatus.InReview,
            _ => WorkStatus.ToDo,
        };
        Assert.Equal((status, meanwhile == Meanwhile.Nothing), (after.Status, after.Homes.Any(home => home.SectionName == "Doing")));
    }

    [Fact]
    public async Task Rules_queued_for_a_date_go_on_after_one_of_them_closes_the_task()
    {
        long filed = await Rules.AddSectionAsync("Filed");
        long seen = await Rules.AddSectionAsync("Seen");
        await Rules.MakeAsync(("Close", ON_DUE_DATE), RuleCast.Set(WorkStatus.Done), RuleCast.MoveTo(filed));
        await Rules.MakeAsync(("See", ON_DUE_DATE), RuleCast.MoveTo(seen));
        await DueAsync(10);
        Cast.MoveTo(Day(10));
        await Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();

        await RunWaitingAsync();

        Assert.Equal((WorkStatus.Done, "Seen"), await Rules.OutcomeAsync(SketchId));
        Assert.Equal(["See", "Close", "Close"], (await Rules.HistoryAsync(Cast.Mona, SketchId)).Where(entry => entry.Actor.Kind == ActorKind.Rule).Select(entry => entry.Actor.Name));
    }

    [Fact]
    public async Task A_subtask_s_date_starts_only_a_rule_that_runs_on_subtasks_from_the_day_it_does()
    {
        await MakeAsync("Plain", ON_DUE_DATE);
        long deep = await MakeAsync("Deep", ON_DUE_DATE);
        long part = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = SketchId, Name = "Part" }, Ct);
        await DueAsync(10, part);
        Assert.Empty(await CheckAsync(10));

        Cast.MoveTo(Day(11));
        RuleForm form = RuleForm.From((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == deep), RuleHolder.OfProject(Cast.ProjectId));
        form.CanRunOnSubtasks = true;
        await Rules.Of(Cast.Mona).SaveRuleAsync(form, Ct);
        Assert.Empty(await CheckAsync(11));

        await DueAsync(13, part);
        Assert.Equal(["Deep"], await CheckAsync(13));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_day_that_passed_before_the_task_above_came_to_the_project_starts_nothing_unless_the_subtask_was_there_itself(bool isThere)
    {
        long deep = await MakeAsync("Deep", ON_DUE_DATE);
        RuleForm form = RuleForm.From((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == deep), RuleHolder.OfProject(Cast.ProjectId));
        form.CanRunOnSubtasks = true;
        await Rules.Of(Cast.Mona).SaveRuleAsync(form, Ct);
        long above = await Cast.Mona.QuickAddOwnAsync(await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId), "Shared");
        long part = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = above, Name = "Part" }, Ct);
        long deepest = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = part, Name = "Detail" }, Ct);
        await DueAsync(10, deepest);
        if (isThere)
            await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = deepest, ProjectId = Cast.ProjectId }, Ct);

        Cast.MoveTo(Day(13));
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = above, ProjectId = Cast.ProjectId }, Ct);

        Assert.Equal(isThere ? ["Deep"] : [], await CheckAsync());
    }

    /// <summary>Has <paramref name="meanwhile" /> happen while the Rule waits to run for the task with <paramref name="taskId" />.</summary>
    private async Task HappenAsync(Meanwhile meanwhile, long taskId)
    {
        switch (meanwhile)
        {
            case Meanwhile.Nothing:
                break;
            case Meanwhile.TaskClosed:
                await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.Done }, Ct);
                break;
            case Meanwhile.RuleSwitchedOff:
                await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = (await FindRuleAsync()).Id }, Ct);
                break;
            case Meanwhile.RuleChanged:
                RuleForm form = RuleForm.From(await FindRuleAsync(), RuleHolder.OfProject(Cast.ProjectId));
                form.Trigger = RuleCast.Comes(RuleDate.Due, new RuleDay(3, RuleDayUnit.Days));
                await Rules.MakeAsync(Cast.Mona, form);
                break;
            case Meanwhile.ProjectCompleted:
                await CompleteProjectAsync();
                break;
            case Meanwhile.DateMoved:
                await DueAsync(14, taskId);
                break;
            case Meanwhile.DateMovedToOneThatStartedIt:
                await DueAsync(9, taskId);
                break;
            case Meanwhile.DueDatePaused:
                await Cast.Mona.RequestApprovalAsync(taskId, Cast.Sami);
                break;
            case Meanwhile.TaskLeftTheProject:
                await Cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = taskId, ProjectId = Cast.ProjectId }, Ct);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(meanwhile), meanwhile, null);
        }
    }

    /// <summary>The one Rule of the cast's project.</summary>
    private async Task<RuleView> FindRuleAsync() => Assert.Single((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules);

    /// <summary>Lets another server, which runs the background workers, run the Rules that wait.</summary>
    private async Task RunWaitingAsync()
    {
        HasanaServer worker = Cast.Workspace.AddServer(HasanaServer.AllInOne);
        worker.Clock.SetUtcNow(Cast.Workspace.Server.Clock.GetUtcNow());
        _ = worker.Services;
        await Rules.RunAsync(worker);
    }

    private async Task CompleteProjectAsync()
    {
        await Cast.Workspace.Server.Api<IStatusUpdateService>(Cast.Mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = Cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Shipped" }, Ct);
        await Cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = Cast.ProjectId, IsCompleted = true }, Ct);
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private protected override Task<long> AddSketchAsync() => Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");

    /// <summary>Has Sami, the lead, set the Due date of a task, the cast's when null, to a day of December.</summary>
    private Task DueAsync(int day, long? taskId = null) => Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId ?? SketchId, Day(day)), Ct);

    private Task SetAsync(WorkStatus status) => Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = SketchId, Status = status }, Ct);

    /// <summary>The names of the Rules a check starts, on the morning of a day of December when one is given.</summary>
    private async Task<IReadOnlyList<string>> CheckAsync(int? day = null)
    {
        if (day is { } given)
            Cast.MoveTo(Day(given));

        await Cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();
        return await Rules.TakeWaitingAsync();
    }

    private async Task ChangeOrganisationAsync(Action<Organisation> change)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        change(await db.Organisations.SingleAsync(Ct));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>What happens between a Rule's day and its run.</summary>
    public enum Meanwhile
    {
        Nothing,
        TaskClosed,
        RuleSwitchedOff,
        RuleChanged,
        ProjectCompleted,
        DateMoved,
        DateMovedToOneThatStartedIt,
        DueDatePaused,
        TaskLeftTheProject,
    }
}
