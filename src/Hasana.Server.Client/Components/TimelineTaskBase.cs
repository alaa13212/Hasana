using Hasana.Server.Client.Timelines;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A task shown among others by its dates, or among those with none, which opens beside them when it is clicked.</summary>
public abstract class TimelineTaskBase : ComponentBase
{
    /// <summary>The task shown.</summary>
    [Parameter, EditorRequired]
    public TimelineTask Task { get; set; } = null!;

    /// <summary>Whether the task's dates break a dependency on a task it waits on.</summary>
    [Parameter]
    public bool IsInConflict { get; set; }

    /// <summary>Whether the task's pane is open.</summary>
    [Parameter]
    public bool IsOpen { get; set; }

    /// <summary>Runs with the task's id when it is clicked.</summary>
    [Parameter]
    public EventCallback<long> OnOpen { get; set; }

    /// <summary>Runs with the task's id when its name is clicked, in place of <see cref="OnOpen" />; left out, the name opens the task like the rest.</summary>
    [Parameter]
    public EventCallback<long> OnOpenName { get; set; }

    protected Task OpenNameAsync() => (OnOpenName.HasDelegate ? OnOpenName : OnOpen).InvokeAsync(Task.Row.Id);
}
