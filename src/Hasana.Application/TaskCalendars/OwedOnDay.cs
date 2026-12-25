using Hasana.Application.MyWork;

namespace Hasana.Application.TaskCalendars;

/// <summary>The reviews or decisions the caller owes on a task by one day, which is the date of <paramref name="Owed" />, and whether that day is past.</summary>
public sealed record OwedOnDay(CalendarTaskView OnTask, OwedOfKind Owed, bool IsLate);
