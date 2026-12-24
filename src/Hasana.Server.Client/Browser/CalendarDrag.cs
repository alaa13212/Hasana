namespace Hasana.Server.Client.Browser;

/// <summary>A drag of a task on a Calendar view, or onto one from beside it, as the browser reports it, with the pointer's place.</summary>
/// <param name="HeldDay">The day the drag took hold of the task on, counted from the first day of year 1; null for a task with no Due date.</param>
/// <param name="Day">The day under the pointer, counted the same way; null while the pointer is not over the calendar.</param>
public readonly record struct CalendarDrag(long TaskId, TimelineDragStage Stage, int? HeldDay, int? Day, TimelinePoint Point);
