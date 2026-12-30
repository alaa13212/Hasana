using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.Components;

/// <summary>What a task's row on the chart of a Timeline or in the grid beside it holds and offers: the task and whether its pane is open.</summary>
public sealed record TimelineRowInputs(TimelineTask Task, bool IsOpen)
{
    /// <summary>The days the chart shows; null in the grid.</summary>
    public TimelineScale? Scale { get; init; }

    /// <summary>Whether the task waits on an open one the person may not read.</summary>
    public bool IsWaitingOnPrivate { get; init; }

    /// <summary>Whether the person may change the task.</summary>
    public bool CanChange { get; init; }

    /// <summary>Whether a dependency can be drawn from the task's bar.</summary>
    public bool CanDraw { get; init; }
}
