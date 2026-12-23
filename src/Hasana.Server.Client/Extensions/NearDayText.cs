using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Days near today, in words.</summary>
public static class NearDayText
{
    /// <summary>How many days from today a day is still put in words.</summary>
    private const int NEAR_DAYS = 7;

    /// <summary>How many days ahead a day goes by the name of its weekday.</summary>
    private const int WEEKDAY_DAYS = 6;

    private const string WEEKDAY_FORMAT = "dddd";
    private const string SHORT_WEEKDAY_FORMAT = "ddd";

    /// <summary><paramref name="day" /> as told from <paramref name="today" />, such as "Tomorrow" or "in 3 days"; null when it is further than a week away.</summary>
    public static string? NearDay(this IStringLocalizer<Strings> localizer, DateOnly day, DateOnly today)
    {
        int days = day.DayNumber - today.DayNumber;
        int distance = Math.Abs(days);
        return days switch
        {
            0 => localizer.Name(RelativeDay.Today),
            1 => localizer.Name(RelativeDay.Tomorrow),
            -1 => localizer.Name(RelativeDay.Yesterday),
            _ when distance > NEAR_DAYS => null,
            _ => localizer[(days > 0 ? "InDays" : "PastDays").PluralKey(distance), distance.ToString(CultureInfo.CurrentCulture)],
        };
    }

    /// <summary><paramref name="words" />, the days of <paramref name="range" /> as they are to be read, after the word for the one date they are, or alone when they are both a project's dates.</summary>
    public static string ProjectDates(this IStringLocalizer<Strings> localizer, DateRange range, string words) => range switch
    {
        { Start: null, End: null } => localizer["SetProjectDates"],
        { Start: null } => localizer["ProjectFinishBy", words.Isolated()],
        { End: null } => localizer["ProjectStartsOn", words.Isolated()],
        _ => words,
    };

    /// <summary><paramref name="day" /> in short as read on <paramref name="today" />.</summary>
    public static string ShortDate(this IStringLocalizer<Strings> localizer, DateOnly day, DateOnly today) => localizer.ShortDates(new DateRange(null, day), today);

    /// <summary>
    ///     The days of <paramref name="range" /> on one short line as read on <paramref name="today" />, such as "Tomorrow", "Friday", "24 Dec" or
    ///     "24 – 29 Dec"; empty for none.
    /// </summary>
    public static string ShortDates(this IStringLocalizer<Strings> localizer, DateRange range, DateOnly today)
    {
        string format = range is { Start: not null, End: not null } ? SHORT_WEEKDAY_FORMAT : WEEKDAY_FORMAT;
        if (range is { Start: { } start, End: { } end } && IsWithinAMonth(start, end) && NearName(end) is null && NearName(start) is null)
            return $"{start.Day.ToString(CultureInfo.CurrentCulture)} – {end.ToDayAndMonth(today)}";

        return range.Join(day => NearName(day) ?? day.ToDayAndMonth(today));

        string? NearName(DateOnly day) => (day.DayNumber - today.DayNumber) switch
        {
            0 => localizer.Name(RelativeDay.Today),
            1 => localizer.Name(RelativeDay.Tomorrow),
            -1 => localizer.Name(RelativeDay.Yesterday),
            > 1 and <= WEEKDAY_DAYS => day.ToString(format, CultureInfo.CurrentCulture),
            _ => null,
        };
    }

    /// <summary><paramref name="day" /> in short as read today by <paramref name="calendar" />; whole while the calendar is null, still being read.</summary>
    public static string ShortDate(this IStringLocalizer<Strings> localizer, DateOnly day, WorkingCalendar? calendar) => localizer.ShortDates(new DateRange(null, day), calendar);

    /// <summary>The days of <paramref name="range" /> in short as read today by <paramref name="calendar" />; whole while the calendar is null, still being read.</summary>
    public static string ShortDates(this IStringLocalizer<Strings> localizer, DateRange range, WorkingCalendar? calendar) =>
        calendar is null ? range.ToShortDates() : localizer.ShortDates(range, calendar.Today);

    private static bool IsWithinAMonth(DateOnly start, DateOnly end) => start < end && start.Year == end.Year && start.Month == end.Month;
}
