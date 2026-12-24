using Hasana.Domain.Calendar;

namespace Hasana.Application.Reports;

/// <summary>The moment the asks still waiting are counted at, in the organisation's calendar.</summary>
public readonly record struct ReportMoment(DateTimeOffset WaitingAt, WorkingCalendar Calendar);
