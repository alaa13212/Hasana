using Hasana.Application.MyWork;

namespace Hasana.Application.TaskCalendars;

/// <summary>The reviews or decisions owed on a task by one day, and the working day they are read on.</summary>
public readonly record struct OwedOnDayReadout(OwedOfKind Owed, DateOnly Today);
