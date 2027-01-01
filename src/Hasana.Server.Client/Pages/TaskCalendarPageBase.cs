using Hasana.Application.Filtering;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Server.Client.CalendarViews;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Timelines;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Pages;

/// <summary>A page whose Calendar view shows tasks of any project, read for the days it shows.</summary>
public abstract class TaskCalendarPageBase : CalendarPageBase
{
    private readonly ShownWithChanges<CalendarSource> _source;
    private WorkingCalendar? _calendar;

    /// <summary>The id told to the last task added here, until the server gave it one of its own.</summary>
    private long _lastAddingId;

    /// <summary>The first and last days <see cref="Source" /> was read for; null before the first read.</summary>
    private (DateOnly First, DateOnly Last)? _readDays;

    /// <summary>What the Calendar view shows; null before the first read.</summary>
    protected CalendarSource? Source => _source.Shown;

    /// <summary>The completion filter the person chose, or the one the page starts with.</summary>
    protected TaskFilter CompletionFilter => WithoutWindow(PickedCompletionFilter ?? OwnCompletionFilter) ?? TaskFilter.All;

    /// <summary>Whether the filter asks for completed tasks, which then show though <see cref="CompletionFilter" /> may hide them.</summary>
    protected bool IsCompletedAsked => AskedCompletion.IsOver(CompletionFilter, Filter);

    /// <summary>Whether a filter, the completion filter included, may hide some of the tasks.</summary>
    protected bool IsNarrowed => IsFiltered || CompletionFilter != TaskFilter.All;

    /// <summary>Whether the tasks of the days shown are still being read.</summary>
    protected bool IsReadingDays => _readDays != ShownDays;

    protected override bool IsReadAhead => NamedView is null;

    protected override object? AskedBesides => IsCalendar ? (ShownDays, PickedCompletionFilter) : null;

    [Inject]
    protected ITaskCalendarService TaskCalendars { get; set; } = null!;

    [Inject]
    protected ITaskService TaskService { get; set; } = null!;

    [Inject]
    protected IUndoOffers UndoOffers { get; set; } = null!;

    [Inject]
    private IShortcuts Toasts { get; set; } = null!;

    [Inject]
    private IStringLocalizer<Strings> Words { get; set; } = null!;

    /// <summary>The first and last days the address has the Calendar view show; null while the organisation's calendar is read.</summary>
    private (DateOnly First, DateOnly Last)? ShownDays => _calendar is { } calendar ? new CalendarPlace(CalendarSpan, CalendarDay ?? calendar.Today).DaysIn(calendar) : null;

    protected TaskCalendarPageBase() => _source = new ShownWithChanges<CalendarSource>(StateHasChanged) { WithRow = TaskListChanges.WithRow };

    protected override async Task OnInitializedAsync()
    {
        Task taking = TakeCalendarAsync();
        await base.OnInitializedAsync();
        if (IsCalendar)
            await taking;
    }

    protected override void ShowAfresh()
    {
        base.ShowAfresh();
        _source.Clear();
        _readDays = null;
    }

    protected override void ShowKept()
    {
        if (IsCalendar && ShownDays is { } days && _source.Resume(Before, KeptAs))
            _readDays = days;
    }

    /// <summary>Reads what the Calendar view shows on the days the address names; throws when the organisation's calendar cannot be read.</summary>
    protected async Task ReadCalendarAsync(CancellationToken cancellationToken)
    {
        _calendar = await OrganisationCalendar.ReadAsync(cancellationToken);
        if (ShownDays is not { } days)
            throw new InvalidOperationException("The Calendar view has no days to show: the organisation's working calendar could not be read.");

        CalendarQuery query = new() { From = days.First, To = days.Last, IsOpenOnly = CompletionFilter == TaskFilter.Incomplete, Where = Filter };
        await _source.ReadAsync(async () =>
        {
            CalendarSource source = await ReadSourceAsync(query, cancellationToken);
            await WhenSettledAsync(cancellationToken);
            return source;
        });
        _readDays = days;
    }

    /// <summary>Reads what <paramref name="query" /> asks of the page's tasks.</summary>
    protected abstract Task<CalendarSource> ReadSourceAsync(CalendarQuery query, CancellationToken cancellationToken);

    private async Task TakeCalendarAsync() => _calendar = await OrganisationCalendar.ReadAsync(CancellationToken.None);

    /// <summary>The project whose page shows the task with <paramref name="taskId" />; null when the calendar does not hold it, or when the reader may read none.</summary>
    protected long? CalendarProjectOf(long? taskId) => Source?.Tasks.FirstOrDefault(task => task.Row.Id == taskId)?.ProjectId;

    /// <summary>Whether the Calendar view shows <paramref name="task" /> once it is added.</summary>
    protected virtual bool IsShownOnceAdded(AddedTask task) => true;

    /// <summary>Shows <paramref name="task" /> in the Calendar view at once, or says that it was added when that shows it nowhere, and adds it; whether it was accepted.</summary>
    protected async Task<bool> AddOnCalendarAsync(AddedTask task)
    {
        bool isShown = IsShownOnceAdded(task);
        TimelineTask added = TimelineTask.From(task, --_lastAddingId);
        bool isAccepted = await IsAcceptedAsync(() => _source.MakeAsync(source => isShown ? source.Holding([.. source.Tasks, added]) : source, () => TaskService.QuickAddAsync(task.Form, CancellationToken.None)));
        if (isAccepted && !isShown)
            Toasts.Say(Words["TaskAddedFor", task.Form.Name.Isolated(), task.Assignee!.Name.Isolated()]);

        return isAccepted;
    }

    /// <summary>Moves a task to a status by its check.</summary>
    protected virtual Task SetStatusAsync(StatusRequest request) => ActAsync(() => _source.MakeRowAsync(RowChange.From(request), () => UndoOffers.SetStatusAsync(TaskService, request)));

    /// <summary>Shows <paramref name="change" /> in the Calendar view at once and runs <paramref name="send" />, taking it back when that fails.</summary>
    protected Task MakeOnCalendarAsync(RowChange change, Func<Task> send) => _source.MakeRowAsync(change, send);

    /// <summary>Shows a change of the open task in the Calendar view at once.</summary>
    protected Task FollowOnCalendarAsync(MadeChange<TaskDetail> made) => _source.FollowRowAsync(RowChange.From(made), made.Sending);
}
