using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>A task on its way to another day of a Calendar view, as the drag took hold of it.</summary>
/// <param name="Moved">The task on the days it would take; null while it is over none.</param>
/// <param name="IsHeld">Whether the pointer still carries the task, rather than its dates being saved.</param>
public sealed record CalendarLanding(TimelineTask Held, TimelineTask? Moved, bool IsHeld)
{
    /// <summary>Whether the task would run on <paramref name="day" />.</summary>
    public bool Covers(DateOnly day) => Moved is { } moved && moved.Start <= day && day <= moved.Due;
}
