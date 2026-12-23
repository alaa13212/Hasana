using System.Globalization;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

public static class ClientDateExtensions
{
    private const string SHORT_DATE_FORMAT = "d";
    private const string DAY_AND_MONTH_FORMAT = "d MMM";
    private const string DAY_MONTH_AND_YEAR_FORMAT = "d MMM yyyy";
    private const string RANGE_MARK = " – ";

    /// <summary>How many days from today a day in another year is still written without its year.</summary>
    private const int CLEAR_DAYS = 90;

    /// <summary>Formats <paramref name="date" /> as a short date in the current culture.</summary>
    public static string ToShortDate(this DateOnly date) => date.ToString(SHORT_DATE_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The two ends of <paramref name="range" /> as short dates in the current culture, or the one it has; empty for none.</summary>
    public static string ToShortDates(this DateRange range) => range.Join(day => day.ToShortDate());

    /// <summary>The days of <paramref name="range" /> as read on <paramref name="today" />, such as "24 Dec", "24 – 29 Dec" or "24 Dec – 3 Jan"; empty for none.</summary>
    public static string ToShortDates(this DateRange range, DateOnly today)
    {
        if (range is not { Start: { } start, End: { } end })
            return range.Join(day => day.ToDayAndMonth(today));

        if (start == end)
            return end.ToDayAndMonth(today);

        bool isWithinAMonth = start.Year == end.Year && start.Month == end.Month;
        return (isWithinAMonth ? start.Day.ToString(CultureInfo.CurrentCulture) : start.ToDayAndMonth(today)) + RANGE_MARK + end.ToDayAndMonth(today);
    }

    /// <summary>The day and month of <paramref name="date" />, such as "24 Dec", with its year when it lies in another year far from <paramref name="today" />.</summary>
    public static string ToDayAndMonth(this DateOnly date, DateOnly today)
    {
        bool isClear = date.Year == today.Year || Math.Abs(date.DayNumber - today.DayNumber) <= CLEAR_DAYS;
        return date.ToString(isClear ? DAY_AND_MONTH_FORMAT : DAY_MONTH_AND_YEAR_FORMAT, CultureInfo.CurrentCulture);
    }

    /// <summary>The name of the month numbered <paramref name="month" />, from 1, in the current culture.</summary>
    public static string MonthName(this int month) => CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(month);

    /// <summary>The ends of <paramref name="range" /> in the words <paramref name="textOf" /> gives each, or the one it has; empty for none.</summary>
    public static string Join(this DateRange range, Func<DateOnly, string> textOf) =>
        string.Join(RANGE_MARK, new[] { range.Start, range.End }.OfType<DateOnly>().Select(textOf));
}
