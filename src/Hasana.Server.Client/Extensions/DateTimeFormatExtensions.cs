using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.Extensions;

/// <summary>A month's calendar laid out in the organisation's week order.</summary>
public static class DateTimeFormatExtensions
{
    private const int WEEKS_SHOWN = 6;

    /// <summary>The first day of the week <paramref name="day" /> falls in, for weeks that start on <paramref name="firstDay" />.</summary>
    public static DateOnly FirstDayOfWeekOf(this DayOfWeek firstDay, DateOnly day) => day.AddDays(-DaysIntoWeek(firstDay, day));

    /// <summary>
    ///     Six weeks starting on <paramref name="firstDay" />, the first one holding the first of the month <paramref name="day" /> falls in,
    ///     with the days of the months before and after it that share them.
    /// </summary>
    public static IEnumerable<DateOnly[]> WeeksOfMonth(this DayOfWeek firstDay, DateOnly day)
    {
        DateOnly first = firstDay.FirstDayOfWeekOf(new DateOnly(day.Year, day.Month, 1));
        return Enumerable.Range(0, WEEKS_SHOWN * WorkingCalendar.DAYS_IN_WEEK).Select(first.AddDays).Chunk(WorkingCalendar.DAYS_IN_WEEK);
    }

    private static int DaysIntoWeek(DayOfWeek firstDay, DateOnly day) =>
        ((int)day.DayOfWeek - (int)firstDay + WorkingCalendar.DAYS_IN_WEEK) % WorkingCalendar.DAYS_IN_WEEK;
}
