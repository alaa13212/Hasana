using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The relative dates of a Task template, in words.</summary>
public static class TemplateDayText
{
    /// <summary>
    ///     The words under <paramref name="key" /> for a date <paramref name="days" /> Working days after the day of use, such as "Due after 3 working
    ///     days", or "Due the same day" for 0.
    /// </summary>
    public static string DayAfterUse(this IStringLocalizer<Strings> localizer, string key, int days) =>
        days == 0 ? localizer[key + "AtOnce"] : localizer[key + "Later", localizer.WorkingDaysInPhrase(days)];
}
