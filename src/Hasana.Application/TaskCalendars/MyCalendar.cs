namespace Hasana.Application.TaskCalendars;

/// <summary>The caller's own calendar: the tasks assigned to them, in the order of their My Tasks, and the reviews and decisions they owe, each on its own date.</summary>
public sealed record MyCalendar(IReadOnlyList<CalendarTaskView> Tasks, IReadOnlyList<OwedOnDay> Owed);
