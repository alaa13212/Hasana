using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Server.Client.CalendarViews;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page whose Calendar view shows tasks of any project, read for the days it shows.</summary>
public abstract class TaskCalendarPageBase : CalendarPageBase
{
    /// <summary>The completion filters the Calendar view offers.</summary>
    protected static readonly IReadOnlyList<TaskFilter> SHOWN_FILTERS = [TaskFilter.All, TaskFilter.Incomplete];

    private WorkingCalendar? _calendar;

    /// <summary>The first and last days <see cref="Source" /> was read for; null before the first read.</summary>
    private (DateOnly First, DateOnly Last)? _readDays;

    /// <summary>What the Calendar view shows; null before the first read.</summary>
    protected CalendarSource? Source { get; private set; }

    /// <summary>The completion filter picked in place of <see cref="OwnCompletionFilter" />; null for none.</summary>
    protected TaskFilter? PickedCompletionFilter { get; private set; }

    /// <summary>The completion filter the Calendar view starts with.</summary>
    protected abstract TaskFilter OwnCompletionFilter { get; }

    protected TaskFilter CompletionFilter => PickedCompletionFilter ?? OwnCompletionFilter;

    /// <summary>Whether a filter the reader picked hides some of the tasks.</summary>
    protected bool IsNarrowed => IsFiltered || PickedCompletionFilter is not (null or TaskFilter.All);

    /// <summary>Whether the tasks of the days shown are still being read.</summary>
    protected bool IsReadingDays => _readDays != ShownDays;

    protected override object? AskedBesides => IsCalendar ? (ShownDays, PickedCompletionFilter) : null;

    [Inject]
    protected ITaskCalendarService TaskCalendars { get; set; } = null!;

    [Inject]
    protected ITaskService TaskService { get; set; } = null!;

    [Inject]
    protected IUndoOffers UndoOffers { get; set; } = null!;

    /// <summary>The first and last days the address has the Calendar view show; null while the organisation's calendar is read.</summary>
    private (DateOnly First, DateOnly Last)? ShownDays => _calendar is { } calendar ? new CalendarPlace(CalendarSpan, CalendarDay ?? calendar.Today).DaysIn(calendar) : null;

    protected override async Task OnInitializedAsync() => _calendar = await OrganisationCalendar.ReadAsync(CancellationToken.None);

    protected override void ShowAfresh()
    {
        base.ShowAfresh();
        Source = null;
        _readDays = null;
        PickedCompletionFilter = null;
    }

    protected override void Show(SavedViewSettings settings)
    {
        PickedCompletionFilter = settings.CompletionFilter;
        base.Show(settings);
    }

    /// <summary>Reads what the Calendar view shows on the days the address names.</summary>
    protected async Task ReadCalendarAsync(CancellationToken cancellationToken)
    {
        _calendar = await OrganisationCalendar.ReadAsync(cancellationToken);
        if (ShownDays is not { } days)
            return;

        CalendarQuery query = new() { From = days.First, To = days.Last, IsOpenOnly = CompletionFilter == TaskFilter.Incomplete, Where = Filter };
        Source = await ReadSourceAsync(query, cancellationToken);
        _readDays = days;
    }

    /// <summary>Reads what <paramref name="query" /> asks of the page's tasks.</summary>
    protected abstract Task<CalendarSource> ReadSourceAsync(CalendarQuery query, CancellationToken cancellationToken);

    /// <summary>Shows the tasks <paramref name="filter" /> lets through.</summary>
    protected Task PickCompletionFilterAsync(TaskFilter filter)
    {
        PickedCompletionFilter = filter == OwnCompletionFilter ? null : filter;
        return LoadAsync();
    }

    /// <summary>The project whose page shows the task with <paramref name="taskId" />; null when the calendar does not hold it, or when the reader may read none.</summary>
    protected long? CalendarProjectOf(long? taskId) => Source?.Tasks.FirstOrDefault(task => task.Row.Id == taskId)?.ProjectId;

    /// <summary>Moves a task to a status by its check.</summary>
    protected Task SetStatusAsync(StatusRequest request) => ActAsync(() => UndoOffers.SetStatusAsync(TaskService, request));
}
