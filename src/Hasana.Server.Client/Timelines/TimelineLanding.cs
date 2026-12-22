namespace Hasana.Server.Client.Timelines;

/// <summary>An undated task on its way onto a Timeline, and the day it would be due on.</summary>
/// <param name="Due">The day; null while the task is not over the calendar.</param>
/// <param name="IsHeld">Whether the pointer still carries the task, rather than its day being saved.</param>
public sealed record TimelineLanding(TimelineTask Task, DateOnly? Due, bool IsHeld);
