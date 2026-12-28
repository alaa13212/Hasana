using Hasana.Application.Activity;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>A Selection whose dates are changed.</summary>
public sealed class SelectionDateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly WEDNESDAY = new(2026, 12, 16);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);
    private static readonly DateOnly NEXT_SUNDAY = new(2026, 12, 20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private long _sketch;
    private long _ink;
    private long _paint;

    private TestWorkspace.Member Sami => _cast.Sami;

    private ISelectionService Selections => Of(Sami);

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _sketch = await AddAsync("Sketch", MONDAY);
        _ink = await AddAsync("Ink", TUESDAY);
        _paint = await AddAsync("Paint", WEDNESDAY);
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task Every_task_gets_the_dates_and_one_Undo_takes_them_all_back()
    {
        SelectionDatesResult changed = await ChangeAsync(new SelectionDatesForm { TaskIds = [_sketch, _ink, _paint], Start = new DateUpdate(TUESDAY), Due = new DateUpdate(THURSDAY) });

        Assert.Equal((3, true), (changed.MovedCount, changed.IsDueDateLater));
        Assert.Equal([(TUESDAY, THURSDAY), (TUESDAY, THURSDAY), (TUESDAY, THURSDAY)], await DatesAsync(_sketch, _ink, _paint));

        await Sami.Dates.UndoDateChangeAsync(changed.UndoToken!.Value, Ct);

        Assert.Equal([(null, MONDAY), (null, TUESDAY), (null, WEDNESDAY)], await DatesAsync(_sketch, _ink, _paint));
        foreach (long taskId in new[] { _sketch, _ink, _paint })
            Assert.DoesNotContain(await HistoryAsync(taskId), entry => entry.Kind == ActivityKind.StartDateChanged);
    }

    [Fact]
    public async Task One_reason_is_kept_for_every_task_whether_it_comes_with_the_dates_or_after_them()
    {
        await ChangeAsync(new SelectionDatesForm { TaskIds = [_sketch, _ink], Due = new DateUpdate(WEDNESDAY), ReasonText = "The brief grew" });
        SelectionDatesResult changed = await ChangeAsync(new SelectionDatesForm { TaskIds = [_sketch, _ink], Due = new DateUpdate(THURSDAY), IsNoticeHeld = true });
        await Sami.Dates.GiveDateChangeReasonAsync(new DateChangeReasonForm { UndoToken = changed.UndoToken!.Value, ReasonText = "And grew again" }, Ct);

        foreach (long taskId in new[] { _sketch, _ink })
        {
            string?[] reasons = (await HistoryAsync(taskId)).Where(entry => entry.Kind == ActivityKind.DueDateChanged).Select(entry => entry.Reason).OfType<string>().Order().ToArray();
            Assert.Equal(["And grew again", "The brief grew"], reasons);
        }
    }

    [Fact]
    public async Task Dependents_outside_the_Selection_shift_and_come_back_with_the_same_Undo_while_those_in_it_keep_the_date_chosen()
    {
        await BlocksAsync(_sketch, _ink);
        await BlocksAsync(_ink, _paint);

        SelectionDatesResult changed = await ChangeAsync(new SelectionDatesForm { TaskIds = [_ink, _sketch], Due = new DateUpdate(THURSDAY) });

        Assert.Equal(_paint, Assert.Single(changed.Shifted).TaskId);
        Assert.Equal([(null, THURSDAY), (null, THURSDAY), (null, NEXT_SUNDAY)], await DatesAsync(_sketch, _ink, _paint));

        await Sami.Dates.UndoDateChangeAsync(changed.UndoToken!.Value, Ct);
        Assert.Equal([(null, MONDAY), (null, TUESDAY), (null, WEDNESDAY)], await DatesAsync(_sketch, _ink, _paint));
    }

    [Fact]
    public async Task A_project_that_shifts_nothing_leaves_its_dependents()
    {
        await _cast.Mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = _cast.ProjectId, ShiftMode = ShiftMode.None }, Ct);
        await BlocksAsync(_ink, _paint);

        SelectionDatesResult changed = await ChangeAsync(new SelectionDatesForm { TaskIds = [_ink, _sketch], Due = new DateUpdate(THURSDAY) });

        Assert.Empty(changed.Shifted);
        Assert.Equal([(null, WEDNESDAY)], await DatesAsync(_paint));
    }

    [Fact]
    public async Task Tasks_that_have_the_date_are_left_and_no_Undo_is_offered_when_none_moved()
    {
        int entries = (await HistoryAsync(_ink)).Count;

        Assert.Equal(1, (await ChangeAsync(new SelectionDatesForm { TaskIds = [_sketch, _ink], Due = new DateUpdate(TUESDAY) })).MovedCount);
        SelectionDatesResult again = await ChangeAsync(new SelectionDatesForm { TaskIds = [_sketch, _ink], Due = new DateUpdate(TUESDAY) });

        Assert.Equal((0, null), (again.MovedCount, again.UndoToken));
        Assert.Equal(entries, (await HistoryAsync(_ink)).Count);
    }

    [Fact]
    public async Task A_task_that_cannot_hold_the_dates_is_named_and_none_changes()
    {
        await Sami.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _paint, Status = WorkStatus.Done }, Ct);
        SelectionRefusedException refused = await RefusedAsync(() => ChangeAsync(new SelectionDatesForm { TaskIds = [_sketch, _ink, _paint], Start = new DateUpdate(TUESDAY) }));

        Assert.Equal([new BlockingTask(_sketch, "Sketch", Refusal.StartDateAfterDueDate), new BlockingTask(_paint, "Paint", Refusal.ClosedTaskDatesNotChanged)], refused.Tasks);
        Assert.Equal([(null, MONDAY), (null, TUESDAY)], await DatesAsync(_sketch, _ink));
        Assert.Equal([new BlockingTask(_paint, "Paint", Refusal.ClosedTaskDatesNotChanged)],
            (await Selections.GetStandingAsync([_sketch, _paint], Ct)).BlockingOf(SelectionAction.ChangeDates));

        BlockingTask[] notAllowed = [new(_sketch, "Sketch", Refusal.DueDateNotAllowed), new(_ink, "Ink", Refusal.DueDateNotAllowed)];
        Assert.Equal(notAllowed, (await RefusedAsync(() => Of(_cast.Omar).ChangeDatesAsync(new SelectionDatesForm { TaskIds = [_sketch, _ink], Due = new DateUpdate(THURSDAY) }, Ct))).Tasks);
    }

    [Fact]
    public async Task The_Requested_date_goes_on_all_and_off_all()
    {
        await Of(_cast.Mona).SetRequestedDateAsync(new SelectionRequestedDateForm { TaskIds = [_sketch, _ink], Date = THURSDAY }, Ct);
        Assert.Equal([THURSDAY, THURSDAY], await RequestedAsync());

        Assert.Equal([new BlockingTask(_sketch, "Sketch", Refusal.RequestedDateNotAllowed)],
            (await RefusedAsync(() => Of(_cast.Omar).SetRequestedDateAsync(new SelectionRequestedDateForm { TaskIds = [_sketch], Date = MONDAY }, Ct))).Tasks);

        await Of(_cast.Mona).SetRequestedDateAsync(new SelectionRequestedDateForm { TaskIds = [_sketch, _ink] }, Ct);
        Assert.Equal([null, null], await RequestedAsync());
    }

    [Fact]
    public async Task A_task_with_more_dependents_than_a_shift_reaches_is_unknown_to_whoever_may_not_read_it()
    {
        long secretProject = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long secret = await _cast.Mona.QuickAddAsync(secretProject, "Merge teams");
        await _cast.Workspace.AddLongChainAsync(secret, (_cast.Mona, secretProject));

        foreach (long unread in new[] { secret, TestWorkspace.UNKNOWN_ID })
        {
            SelectionRefusedException refused = await RefusedAsync(() => Of(_cast.Omar).ChangeDatesAsync(new SelectionDatesForm { TaskIds = [_sketch, unread], Due = new DateUpdate(THURSDAY) }, Ct));
            Assert.Equal([new BlockingTask(_sketch, "Sketch", Refusal.DueDateNotAllowed), new BlockingTask(unread, null, Refusal.UnknownTask)], refused.Tasks);
        }
    }

    private static Task<SelectionRefusedException> RefusedAsync(Func<Task> call) => Assert.ThrowsAsync<SelectionRefusedException>(call);

    private ISelectionService Of(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ISelectionService>(member.Browser);

    private Task<SelectionDatesResult> ChangeAsync(SelectionDatesForm form) => Selections.ChangeDatesAsync(form, Ct);

    /// <summary>Adds a task of Mona's own that is due on <paramref name="due" />.</summary>
    private async Task<long> AddAsync(string name, DateOnly due)
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, name);
        await Sami.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = task, Due = new DateUpdate(due) }, Ct);
        return task;
    }

    private Task BlocksAsync(long blocking, long blocked) =>
        _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking, Direction = DependencyDirection.BlockedBy }, Ct);

    private async Task<(DateOnly? Start, DateOnly? Due)[]> DatesAsync(params long[] taskIds)
    {
        List<(DateOnly? Start, DateOnly? Due)> dates = [];
        foreach (long taskId in taskIds)
        {
            TaskDetail task = await Sami.Tasks.GetTaskAsync(taskId, Ct);
            dates.Add((task.StartDate, task.DueDate));
        }

        return dates.ToArray();
    }

    private async Task<DateOnly?[]> RequestedAsync() => [(await Sami.Tasks.GetTaskAsync(_sketch, Ct)).RequestedDate, (await Sami.Tasks.GetTaskAsync(_ink, Ct)).RequestedDate];

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(long taskId) => _cast.Workspace.Server.Api<ITaskActivityService>(Sami.Browser).GetActivityAsync(taskId, Ct);
}
