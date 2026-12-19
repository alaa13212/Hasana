namespace Hasana.Server.Client.Extensions;

/// <summary>A month's calendar laid out in the organisation's week order.</summary>
public static class DateTimeFormatExtensions
{
    /// <summary>The number of days in a week.</summary>
    internal const int DAYS_IN_WEEK = 7;

    /// <summary>The seven days of the week, starting from <paramref name="firstDay" />.</summary>
    public static IEnumerable<DayOfWeek> WeekDays(this DayOfWeek firstDay) =>
        Enumerable.Range(0, DAYS_IN_WEEK).Select(offset => (DayOfWeek)(((int)firstDay + offset) % DAYS_IN_WEEK));

    /// <summary>The first day of the week <paramref name="day" /> falls in, for weeks that start on <paramref name="firstDay" />.</summary>
    public static DateOnly FirstDayOfWeekOf(this DayOfWeek firstDay, DateOnly day) => day.AddDays(-DaysIntoWeek(firstDay, day));

    /// <summary>
    ///     The weeks of the month <paramref name="day" /> falls in, seven cells each starting on <paramref name="firstDay" />,
    ///     with null for the cells outside the month.
    /// </summary>
    public static IEnumerable<DateOnly?[]> WeeksOfMonth(this DayOfWeek firstDay, DateOnly day)
    {
        DateOnly first = new(day.Year, day.Month, 1);
        int leadingBlanks = DaysIntoWeek(firstDay, first);
        DateOnly?[] cells = Enumerable.Repeat<DateOnly?>(null, leadingBlanks)
            .Concat(Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month)).Select(offset => (DateOnly?)first.AddDays(offset)))
            .ToArray();
        return cells.Chunk(DAYS_IN_WEEK).Select(week => week.Concat(Enumerable.Repeat<DateOnly?>(null, DAYS_IN_WEEK - week.Length)).ToArray());
    }

    private static int DaysIntoWeek(DayOfWeek firstDay, DateOnly day) =>
        ((int)day.DayOfWeek - (int)firstDay + DAYS_IN_WEEK) % DAYS_IN_WEEK;
}
