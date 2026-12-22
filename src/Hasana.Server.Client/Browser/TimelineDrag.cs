namespace Hasana.Server.Client.Browser;

/// <summary>A drag of a task's bar on a Timeline as the browser reports it, with the pointer's place in the window, in pixels.</summary>
/// <param name="Days">How many days later the pointer is than where the drag began; negative for earlier.</param>
public readonly record struct TimelineDrag(long TaskId, TimelineGrip Grip, TimelineDragStage Stage, int Days, int X, int Y)
{
    /// <summary>The pointer's place.</summary>
    public TimelinePoint Point => new(X, Y);
}
