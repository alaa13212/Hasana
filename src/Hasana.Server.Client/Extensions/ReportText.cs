using System.Globalization;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The figures of a Report, in words.</summary>
public static class ReportText
{
    private const int HOURS_IN_DAY = 24;
    private const string AMOUNT_FORMAT = "0.#";
    private const string SHARE_FORMAT = "P0";

    /// <summary>The hours of <paramref name="time" /> as a Report shows them: whole, one at least, and from a day on in tenths of a day.</summary>
    public static double ToShownHours(this TimeSpan time) => Math.Round(time.TotalHours) < HOURS_IN_DAY
        ? Math.Max(1, Math.Round(time.TotalHours))
        : Math.Round(time.TotalDays, 1) * HOURS_IN_DAY;

    /// <summary><paramref name="hours" /> as hours, or from a day on as days of 24 hours, such as "4 h" or "1.5 days".</summary>
    public static string Duration(this IStringLocalizer<Strings> localizer, double hours) =>
        hours < HOURS_IN_DAY ? localizer.Amount("DurationHours", hours) : localizer.Amount("DurationDays", hours / HOURS_IN_DAY);

    /// <summary><paramref name="days" /> working days, such as "1.5 working days".</summary>
    public static string WorkingDays(this IStringLocalizer<Strings> localizer, double days) => localizer.Amount("DurationWorkingDays", days);

    /// <summary>The difference <paramref name="share" /> between two shares in percentage points, such as "5 points".</summary>
    public static string PercentagePoints(this IStringLocalizer<Strings> localizer, double share) => localizer.Amount("PercentagePoints", Math.Round(share * 100));

    /// <summary><paramref name="share" /> as a whole percentage, such as "20%".</summary>
    public static string ToShareText(this double share) => share.ToString(SHARE_FORMAT, CultureInfo.CurrentCulture);

    /// <summary><paramref name="count" /> as a whole number.</summary>
    public static string ToCountText(this double count) => count.ToString("0", CultureInfo.CurrentCulture);

    /// <summary>The words under <paramref name="key" /> for <paramref name="amount" /> to one decimal.</summary>
    private static string Amount(this IStringLocalizer<Strings> localizer, string key, double amount)
    {
        double shown = Math.Round(amount, 1);
        string words = double.IsInteger(shown) ? key.PluralKey((int)shown) : key + "Other";
        return localizer[words, shown.ToString(AMOUNT_FORMAT, CultureInfo.CurrentCulture)];
    }
}
