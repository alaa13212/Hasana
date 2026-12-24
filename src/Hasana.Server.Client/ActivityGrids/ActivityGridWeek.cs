using System.Globalization;
using Hasana.Application.ActivityGrids;
using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.ActivityGrids;

/// <summary>A column of an Activity grid: the days of one week it shows, how many of the week come before them, and the month named above it, if any.</summary>
public sealed record ActivityGridWeek(IReadOnlyList<DateOnly> Days, int DaysBefore, string? MonthName)
{
    /// <summary>The fewest columns a month's name takes, so that names beside each other never meet or run past the grid.</summary>
    private const int NAME_WIDTH = 3;

    /// <summary>The weeks <paramref name="grid" /> shows, each starting on the first working day of <paramref name="calendar" />.</summary>
    public static IReadOnlyList<ActivityGridWeek> ListOf(ActivityGridView grid, WorkingCalendar calendar)
    {
        DateOnly start = calendar.StartOfWeek(grid.From);
        List<DateOnly[]> weeks = Enumerable.Range(start.DayNumber, grid.To.DayNumber - start.DayNumber + 1).Select(DateOnly.FromDayNumber).Chunk(WorkingCalendar.DAYS_IN_WEEK)
            .Select(week => week.Where(day => day >= grid.From).ToArray()).ToList();
        return weeks.Select((days, place) => new ActivityGridWeek(
            days,
            place == 0 ? grid.From.DayNumber - start.DayNumber : 0,
            IsNamed(weeks, place) ? CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(days[^1].Month) : null)).ToList();
    }

    /// <summary>Whether a month's name stands over the week at <paramref name="place" />: one in which a month begins, or the first, where the name has room.</summary>
    private static bool IsNamed(List<DateOnly[]> weeks, int place)
    {
        if (place > weeks.Count - NAME_WIDTH)
            return false;

        return BeginsMonth(weeks[place]) || (place == 0 && !weeks.Take(NAME_WIDTH).Any(BeginsMonth));
    }

    private static bool BeginsMonth(DateOnly[] week) => week.Any(day => day.Day == 1);
}
