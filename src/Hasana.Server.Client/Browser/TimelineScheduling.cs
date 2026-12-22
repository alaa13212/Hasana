namespace Hasana.Server.Client.Browser;

/// <summary>A drag of a task with no Due date onto a Timeline as the browser reports it, with the pointer's place in the window, in pixels.</summary>
/// <param name="Day">The day under the pointer, counted from the first day of year 1; null while the pointer is not over the calendar.</param>
public readonly record struct TimelineScheduling(long TaskId, TimelineDragStage Stage, int? Day, int X, int Y)
{
    /// <summary>The pointer's place.</summary>
    public TimelinePoint Point => new(X, Y);
}
