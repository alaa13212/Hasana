using System.Globalization;

namespace Hasana.Server.Client.Extensions;

public static class ClientDateExtensions
{
    /// <summary>How many days from today a day and month still name one date without its year.</summary>
    private const int DAYS_WITHOUT_YEAR = 182;

    private const string HOUR_FORMAT = "HH:mm";

    private const string DAY_AND_MONTH_FORMAT = "d MMM";
    private const string WHOLE_DATE_FORMAT = "d";
    private const string SHORT_WEEKDAY_FORMAT = "ddd";
    private const string WEEKDAY_FORMAT = "dddd";
    private const string WEEKDAY_DAY_AND_MONTH_FORMAT = "dddd d MMMM";
    private const string WEEKDAY_AND_WHOLE_DATE_FORMAT = "dddd d MMMM yyyy";
    private const string MONTH_FORMAT = "MMMM";
    private const string MONTH_AND_YEAR_FORMAT = "MMMM yyyy";

    /// <summary><paramref name="date" /> whole, always with its year, such as "24 Dec 2026", for a reader whose today is not known.</summary>
    public static string ToWholeDate(this DateOnly date) => date.ToString(WHOLE_DATE_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The day and month of <paramref name="date" />, such as "24 Dec".</summary>
    public static string ToDayAndMonth(this DateOnly date) => date.ToString(DAY_AND_MONTH_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The day and month of <paramref name="date" />, such as "24 Dec", with its year when it is half a year or more from <paramref name="today" />.</summary>
    public static string ToDayAndMonth(this DateOnly date, DateOnly today) => date.NeedsYear(today) ? date.ToWholeDate() : date.ToDayAndMonth();

    /// <summary>Whether <paramref name="date" /> is so far from <paramref name="today" /> that its day and month could be read as another year's.</summary>
    public static bool NeedsYear(this DateOnly date, DateOnly today) => Math.Abs(date.DayNumber - today.DayNumber) > DAYS_WITHOUT_YEAR;

    /// <summary>The short day of the week with the day and month of <paramref name="date" />, such as "Thu 24 Dec", with its year when it is half a year or more from <paramref name="today" />.</summary>
    public static string ToShortWeekdayAndDay(this DateOnly date, DateOnly today) => $"{date.ToString(SHORT_WEEKDAY_FORMAT, CultureInfo.CurrentCulture)} {date.ToDayAndMonth(today)}";

    /// <summary>The month of <paramref name="date" />, such as "December", with its year when that is not the year of <paramref name="today" />.</summary>
    public static string ToMonth(this DateOnly date, DateOnly today) => date.ToString(date.Year == today.Year ? MONTH_FORMAT : MONTH_AND_YEAR_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The day of the week of <paramref name="date" />, such as "Thursday".</summary>
    public static string ToWeekday(this DateOnly date) => date.ToString(WEEKDAY_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The day of the week, day and month of <paramref name="date" />, such as "Thursday 24 December".</summary>
    public static string ToWeekdayDayAndMonth(this DateOnly date) => date.ToString(WEEKDAY_DAY_AND_MONTH_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The day of the week, day, month and year of <paramref name="date" />, such as "Thursday 24 December 2026".</summary>
    public static string ToWeekdayAndWholeDate(this DateOnly date) => date.ToString(WEEKDAY_AND_WHOLE_DATE_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The month and year of <paramref name="date" />, such as "December 2026".</summary>
    public static string ToMonthAndYear(this DateOnly date) => date.ToString(MONTH_AND_YEAR_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The name of the month numbered <paramref name="month" />, from 1, in the current culture.</summary>
    public static string MonthName(this int month) => CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(month);

    /// <summary>The start of the hour <paramref name="hour" /> of a day, from 0, such as "08:00".</summary>
    public static string HourOfDay(this int hour) => new TimeOnly(hour, 0).ToTimeOfDay();

    /// <summary>The hour and minute of <paramref name="time" />, such as "08:30".</summary>
    public static string ToTimeOfDay(this TimeOnly time) => time.ToString(HOUR_FORMAT, CultureInfo.CurrentCulture);
}
