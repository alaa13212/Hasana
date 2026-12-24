using Hasana.Application.ActivityGrids;
using Hasana.Domain.Calendar;

namespace Hasana.Infrastructure.ActivityGrids;

/// <summary>The time finished work is read over, from <paramref name="From" /> until just before <paramref name="Until" />, whose days begin and end in <paramref name="TimeZone" />.</summary>
internal readonly record struct FinishedWorkSpan(DateTimeOffset From, DateTimeOffset Until, string TimeZone)
{
    /// <summary>The time from the first of <paramref name="dates" /> to the end of the last.</summary>
    public static FinishedWorkSpan Of(ActivityGridDates dates, WorkingCalendar calendar) => new(calendar.StartOf(dates.From), calendar.StartOf(dates.To.AddDays(1)), calendar.TimeZoneId);

    /// <summary>All the time before <paramref name="year" /> begins.</summary>
    public static FinishedWorkSpan Before(int year, WorkingCalendar calendar) => new(DateTimeOffset.MinValue, calendar.StartOf(new DateOnly(year, 1, 1)), calendar.TimeZoneId);
}
