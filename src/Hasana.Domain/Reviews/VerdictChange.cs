using Hasana.Domain.Calendar;

namespace Hasana.Domain.Reviews;

/// <summary>A verdict a reviewer gives on the current round of a deliverable in place of the one they gave before.</summary>
public readonly record struct VerdictChange(Deliverable Deliverable, ReviewVerdict Verdict, WorkingCalendar Calendar);
