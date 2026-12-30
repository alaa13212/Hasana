using Hasana.Application.HomePages;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A part of the Upcoming deadlines Widget that reads and lists deadlines of its teams.</summary>
public abstract class DeadlinesComponentBase : ActingComponentBase
{
    private readonly ShownWithChanges<WidgetDeadlines> _deadlines;
    private bool _isWhole;

    /// <summary>The id of the task open beside the page; null for none.</summary>
    [Parameter]
    public long? OpenTaskId { get; set; }

    /// <summary>Runs with the element id of the link by which a person opens a task beside the page.</summary>
    [Parameter]
    public EventCallback<string> OnOpenTask { get; set; }

    /// <summary>Runs with the status the person's tick asks for.</summary>
    [Parameter]
    public EventCallback<StatusRequest> OnStatus { get; set; }

    [CascadingParameter]
    private WidgetSlot Slot { get; set; } = null!;

    [Inject]
    private IWidgetDeadlinesService Deadlines { get; set; } = null!;

    /// <summary>What was read, with the changes made to it; null while it loads.</summary>
    protected WidgetDeadlines? Read => _deadlines.Shown;

    /// <summary>Whether it lists what is past instead of what is coming.</summary>
    protected virtual bool IsPast => false;

    protected override bool IsReadOnNewDay => true;

    protected override ReadSource LoadsFor => new(this, Slot.TeamsKey);

    protected DeadlinesComponentBase() => _deadlines = new ShownWithChanges<WidgetDeadlines>(StateHasChanged) { WithRow = TaskListChanges.WithRow };

    /// <summary>What the list tells of the task with <paramref name="taskId" />; null when it does not list it.</summary>
    public virtual ToldTask? FindTold(long taskId) =>
        Read?.Items.FirstOrDefault(item => item.Task?.Id == taskId) is { Task: { } task } item && ToldTask.Of(task, item.ProjectId) is { } told ? told with { CanChange = item.CanChange } : null;

    /// <summary>Reads the deadlines again after a task was changed on the page.</summary>
    public virtual Task RefreshAsync() => ReloadAsync();

    protected override Task ReadAsync(CancellationToken cancellationToken)
    {
        _deadlines.Resume(Before, (Slot.TeamsKey, IsPast));
        return _deadlines.ReadAsync(() => Deadlines.GetAsync(new WidgetDeadlinesQuery { TeamIds = Slot.Place.TeamIds?.ToList(), IsPast = IsPast, IsWhole = _isWhole }, cancellationToken));
    }

    /// <summary>Reads every deadline, those cut off included.</summary>
    protected Task ReadAllAsync()
    {
        _isWhole = true;
        return ReloadAsync();
    }
}
