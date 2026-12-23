using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Days in words, as read today.</summary>
public static class NearDayText
{
    /// <summary>How many days from today a day is still put in words.</summary>
    private const int NEAR_DAYS = 7;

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

    /// <summary>What heads the things of <paramref name="day" /> in a list by day: "Today", "Yesterday" or the date.</summary>
    public static string DayHeading(this IStringLocalizer<Strings> localizer, DateOnly day, WorkingCalendar calendar) => (calendar.Today.DayNumber - day.DayNumber) switch
    {
        0 => localizer.Name(RelativeDay.Today),
        1 => localizer.Name(RelativeDay.Yesterday),
        _ => localizer.ShortDate(day, calendar),
    };

    /// <summary><paramref name="day" /> as read on <paramref name="today" />, such as "24 Dec" or "5 Jan 2027".</summary>
    public static string ShortDate(this IStringLocalizer<Strings> localizer, DateOnly day, DateOnly today) => localizer.ShortDates(new DateRange(null, day), today);

    /// <summary>The days of <paramref name="range" /> on one line as read on <paramref name="today" />, such as "24 Dec" or "24 – 29 Dec"; empty for none.</summary>
    public static string ShortDates(this IStringLocalizer<Strings> localizer, DateRange range, DateOnly today) => range.ToShortDates(today);

    /// <summary><paramref name="day" /> as read today by <paramref name="calendar" />; whole while the calendar is null, still being read.</summary>
    public static string ShortDate(this IStringLocalizer<Strings> localizer, DateOnly day, WorkingCalendar? calendar) => localizer.ShortDates(new DateRange(null, day), calendar);

    /// <summary>The days of <paramref name="range" /> as read today by <paramref name="calendar" />; whole while the calendar is null, still being read.</summary>
    public static string ShortDates(this IStringLocalizer<Strings> localizer, DateRange range, WorkingCalendar? calendar) =>
        calendar is null ? range.ToShortDates() : localizer.ShortDates(range, calendar.Today);
}
