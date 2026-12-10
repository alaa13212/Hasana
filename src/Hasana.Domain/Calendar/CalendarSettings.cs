namespace Hasana.Domain.Calendar;

/// <summary>The organisation settings that working days are counted in.</summary>
/// <param name="WorkWeek">The days of the organisation's one work week.</param>
/// <param name="TimeZone">The organisation's IANA time zone, such as Asia/Riyadh.</param>
public sealed record CalendarSettings(IReadOnlyList<DayOfWeek> WorkWeek, string TimeZone);
