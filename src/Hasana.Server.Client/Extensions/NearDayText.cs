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
            _ => localizer.DaysAway(days),
        };
    }

    /// <summary><paramref name="day" /> by its name on <paramref name="today" />: "Yesterday", "Today", "Tomorrow" or the day of the week, such as "Thursday", of the days after; null when it is further away.</summary>
    public static string? DayName(this IStringLocalizer<Strings> localizer, DateOnly day, DateOnly today) => (day.DayNumber - today.DayNumber) switch
    {
        >= -1 and <= 1 => localizer.NearDay(day, today),
        > 1 and < NEAR_DAYS => day.ToWeekday(),
        _ => null,
    };

    /// <summary>The day or days <paramref name="date" /> counts from today, such as "in 3 days", "10 days ago" or "Next 14 days".</summary>
    public static string CountedDay(this IStringLocalizer<Strings> localizer, FilterDate date) => date.Kind switch
    {
        RelativeDay.NextDays or RelativeDay.LastDays => localizer[EnumStringExtensions.KeyOf(date.Kind).PluralKey(date.Count), date.Count.ToString(CultureInfo.CurrentCulture)],
        _ => localizer.DaysAway(date.Kind == RelativeDay.DaysAgo ? -date.Count : date.Count),
    };

    /// <summary>The project's dates in <paramref name="range" /> as read today by <paramref name="calendar" />: after the word for the one date they are, or alone when they are both.</summary>
    public static string ProjectDates(this IStringLocalizer<Strings> localizer, DateRange range, WorkingCalendar? calendar) => range switch
    {
        { Start: null, End: null } => localizer["SetProjectDates"],
        { Start: null } => localizer["ProjectFinishBy", localizer.ShortDates(range, calendar).Isolated()],
        { End: null } => localizer["ProjectStartsOn", localizer.ShortDates(range, calendar).Isolated()],
        _ => localizer.ShortDates(range, calendar),
    };

    /// <summary>
    ///     What heads the things of <paramref name="day" /> in a list with the latest first: "Today", "Yesterday", "Earlier this week", "Last week" or the month. The
    ///     further back, the more days share a heading.
    /// </summary>
    public static string PeriodHeading(this IStringLocalizer<Strings> localizer, DateOnly day, WorkingCalendar calendar)
    {
        DateOnly today = calendar.Today;
        DateOnly week = calendar.StartOfWeek(today);
        return (today.DayNumber - day.DayNumber) switch
        {
            0 => localizer.Name(RelativeDay.Today),
            1 => localizer.Name(RelativeDay.Yesterday),
            _ when day >= week => localizer["EarlierThisWeek"],
            _ when day >= week.AddDays(-WorkingCalendar.DAYS_IN_WEEK) => localizer["LastWeek"],
            _ => day.ToMonth(today),
        };
    }

    /// <summary><paramref name="day" /> as read today by <paramref name="calendar" />; whole while the calendar is null, still being read.</summary>
    public static string ShortDate(this IStringLocalizer<Strings> localizer, DateOnly day, WorkingCalendar? calendar) => localizer.ShortDates(new DateRange(null, day), calendar);

    /// <summary>
    ///     The days of <paramref name="range" /> on one line as read today by <paramref name="calendar" />, such as "24 Dec", "5 Jan 2028" or "24 – 29 Dec"; empty for
    ///     none, and whole while the calendar is null, still being read.
    /// </summary>
    public static string ShortDates(this IStringLocalizer<Strings> localizer, DateRange range, WorkingCalendar? calendar) => WrittenRange.From(range, calendar?.Today).Text;

    private static string DaysAway(this IStringLocalizer<Strings> localizer, int days)
    {
        int distance = Math.Abs(days);
        return localizer[(days < 0 ? "PastDays" : "InDays").PluralKey(distance), distance.ToString(CultureInfo.CurrentCulture)];
    }
}
