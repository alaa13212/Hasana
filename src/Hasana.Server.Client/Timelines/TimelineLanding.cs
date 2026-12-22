using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Timelines;

/// <summary>An undated task on its way onto a Timeline, with the day it would be due on and the pointer's place.</summary>
/// <param name="Due">The day; null while the task is not over the calendar.</param>
/// <param name="IsHeld">Whether the pointer still carries the task, rather than its day being saved.</param>
public sealed record TimelineLanding(TimelineTask Task, DateOnly? Due, bool IsHeld, TimelinePoint At);
