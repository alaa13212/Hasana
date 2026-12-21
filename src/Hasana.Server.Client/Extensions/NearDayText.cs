using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Days near today, in words.</summary>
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
}
