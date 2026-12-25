using System.Globalization;
using Hasana.Application.Reports;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The figures of a Report, in words.</summary>
public static class ReportText
{
    /// <summary>The fewest hours a Report tells exactly.</summary>
    public const double LEAST_EXACT_HOURS = 1;

    /// <summary>What stands in a table where there is nothing to measure.</summary>
    public const string NO_FIGURE = "–";

    private const int HOURS_IN_DAY = 24;
    private const int DUAL = 2;
    private const string IN_PHRASE = "InPhrase";
    private const string AMOUNT_FORMAT = "0.#";
    private const string SHARE_FORMAT = "P0";

    /// <summary>The days a Report counts as days and months, with the year where the day alone is not clear; whole while <paramref name="calendar" /> is null, still being read.</summary>
    public static string ShortDates(this IStringLocalizer<Strings> localizer, ReportDates dates, WorkingCalendar? calendar) =>
        localizer.ShortDates(new DateRange(dates.From, dates.To), calendar);

    /// <summary>The hours of <paramref name="time" /> as a Report shows them: whole, 0 under <see cref="LEAST_EXACT_HOURS" />, and from a day on in tenths of a day.</summary>
    public static double ToShownHours(this TimeSpan time) =>
        time.TotalHours < LEAST_EXACT_HOURS ? 0
        : Math.Round(time.TotalHours) < HOURS_IN_DAY ? Math.Round(time.TotalHours)
        : Math.Round(time.TotalDays, 1) * HOURS_IN_DAY;

    /// <summary>The hours of <paramref name="time" /> with what is begun left out: whole hours, and from a day on those of whole days.</summary>
    public static double ToWholeHours(this TimeSpan time) => time.Days >= 1 ? time.Days * HOURS_IN_DAY : Math.Floor(time.TotalHours);

    /// <summary><paramref name="share" /> as a Report shows it, in whole percentages.</summary>
    public static double ToShownShare(this double share) => Math.Round(share, 2, MidpointRounding.AwayFromZero);

    /// <summary><paramref name="hours" /> as hours, or from a day on as days of 24 hours, such as "Less than 1 h", "4 h" or "1.5 days".</summary>
    public static string Duration(this IStringLocalizer<Strings> localizer, double hours) =>
        hours < LEAST_EXACT_HOURS ? localizer["DurationUnderHour"]
        : hours < HOURS_IN_DAY ? localizer.Amount("DurationHours", hours)
        : localizer.Amount("DurationDays", hours / HOURS_IN_DAY);

    /// <summary>The words of <see cref="Duration" /> as they stand after a preposition, such as "less than 1 h".</summary>
    public static string DurationInPhrase(this IStringLocalizer<Strings> localizer, double hours) =>
        hours < LEAST_EXACT_HOURS ? localizer["DurationUnderHour" + IN_PHRASE]
        : hours < HOURS_IN_DAY ? localizer.AmountInPhrase("DurationHours", hours)
        : localizer.AmountInPhrase("DurationDays", hours / HOURS_IN_DAY);

    /// <summary><paramref name="days" /> days as they stand after a preposition.</summary>
    public static string DaysInPhrase(this IStringLocalizer<Strings> localizer, double days) => localizer.AmountInPhrase("DurationDays", days);

    /// <summary><paramref name="days" /> working days, such as "1.5 working days".</summary>
    public static string WorkingDays(this IStringLocalizer<Strings> localizer, double days) => localizer.Amount("DurationWorkingDays", days);

    /// <summary>The words of <see cref="WorkingDays" /> as they stand after a preposition.</summary>
    public static string WorkingDaysInPhrase(this IStringLocalizer<Strings> localizer, double days) => localizer.AmountInPhrase("DurationWorkingDays", days);

    /// <summary>The difference <paramref name="share" /> between two shares in percentage points as it stands after a preposition, such as "5 points".</summary>
    public static string PercentagePoints(this IStringLocalizer<Strings> localizer, double share) => localizer.AmountInPhrase("PercentagePoints", Math.Round(share * 100));

    /// <summary><paramref name="share" /> as a whole percentage, such as "20%".</summary>
    public static string ToShareText(this double share) => share.ToString(SHARE_FORMAT, CultureInfo.CurrentCulture);

    /// <summary><paramref name="count" /> as a whole number.</summary>
    public static string ToCountText(this double count) => count.ToString("0", CultureInfo.CurrentCulture);

    /// <summary>How many of <paramref name="reviews" /> were late, with their share when anything was asked, such as "3 (25%)".</summary>
    public static string LateText(this ReviewFigures reviews)
    {
        string late = ((double)reviews.Late).ToCountText();
        return reviews.LateShare is { } share ? $"{late} ({share.ToShownShare().ToShareText()})" : late;
    }

    /// <summary>The words under <paramref name="key" /> for <paramref name="amount" /> to one decimal as they stand after a preposition, where Arabic inflects its dual.</summary>
    private static string AmountInPhrase(this IStringLocalizer<Strings> localizer, string key, double amount)
    {
        double shown = Math.Round(amount, 1);
        return double.IsInteger(shown) && (int)shown == DUAL ? localizer[key.PluralKey(DUAL) + IN_PHRASE] : localizer.Amount(key, amount);
    }

    /// <summary>The words under <paramref name="key" /> for <paramref name="amount" /> to one decimal.</summary>
    private static string Amount(this IStringLocalizer<Strings> localizer, string key, double amount)
    {
        double shown = Math.Round(amount, 1);
        string words = double.IsInteger(shown) ? key.PluralKey((int)shown) : key + "Other";
        return localizer[words, shown.ToString(AMOUNT_FORMAT, CultureInfo.CurrentCulture)];
    }
}
