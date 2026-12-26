using Hasana.Application.HomePages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A part of the Upcoming deadlines Widget that reads and lists deadlines of its teams.</summary>
public abstract class DeadlinesComponentBase : ActingComponentBase
{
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

    /// <summary>What was read; null while it loads.</summary>
    protected WidgetDeadlines? Read { get; private set; }

    /// <summary>Whether it lists what is past instead of what is coming.</summary>
    protected virtual bool IsPast => false;

    protected override bool ShouldShowRecent => true;

    protected override ReadSource LoadsFor => new(this, Slot.TeamsKey);

    /// <summary>Reads the deadlines again after a task was changed on the page.</summary>
    public virtual Task RefreshAsync() => ReloadAsync();

    protected override async Task ReadAsync(CancellationToken cancellationToken) =>
        Read = await Deadlines.GetAsync(new WidgetDeadlinesQuery { TeamIds = Slot.Place.TeamIds?.ToList(), IsPast = IsPast, IsWhole = _isWhole }, cancellationToken);

    /// <summary>Reads every deadline, those cut off included.</summary>
    protected Task ReadAllAsync()
    {
        _isWhole = true;
        return ReloadAsync();
    }
}
