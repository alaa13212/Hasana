using System.Globalization;

namespace Hasana.Server.Client.Extensions;

/// <summary>A month's calendar laid out in a culture's week order.</summary>
public static class DateTimeFormatExtensions
{
    /// <summary>The number of days in a week.</summary>
    internal const int DAYS_IN_WEEK = 7;

    /// <summary>The seven days of the week, starting from <paramref name="format" />'s first day of the week.</summary>
    public static IEnumerable<DayOfWeek> WeekDays(this DateTimeFormatInfo format) =>
        Enumerable.Range(0, DAYS_IN_WEEK).Select(offset => (DayOfWeek)(((int)format.FirstDayOfWeek + offset) % DAYS_IN_WEEK));

    /// <summary>The first day, in <paramref name="format" />'s week order, of the week <paramref name="day" /> falls in.</summary>
    public static DateOnly FirstDayOfWeekOf(this DateTimeFormatInfo format, DateOnly day) => day.AddDays(-DaysIntoWeek(format, day));

    /// <summary>
    ///     The weeks of the month <paramref name="day" /> falls in, seven cells each in <paramref name="format" />'s week
    ///     order, with null for the cells outside the month.
    /// </summary>
    public static IEnumerable<DateOnly?[]> WeeksOfMonth(this DateTimeFormatInfo format, DateOnly day)
    {
        DateOnly first = new(day.Year, day.Month, 1);
        int leadingBlanks = DaysIntoWeek(format, first);
        DateOnly?[] cells = Enumerable.Repeat<DateOnly?>(null, leadingBlanks)
            .Concat(Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month)).Select(offset => (DateOnly?)first.AddDays(offset)))
            .ToArray();
        return cells.Chunk(DAYS_IN_WEEK).Select(week => week.Concat(Enumerable.Repeat<DateOnly?>(null, DAYS_IN_WEEK - week.Length)).ToArray());
    }

    /// <summary>How many days <paramref name="day" /> falls after the first day of its week in <paramref name="format" />.</summary>
    private static int DaysIntoWeek(DateTimeFormatInfo format, DateOnly day) =>
        ((int)day.DayOfWeek - (int)format.FirstDayOfWeek + DAYS_IN_WEEK) % DAYS_IN_WEEK;
}
