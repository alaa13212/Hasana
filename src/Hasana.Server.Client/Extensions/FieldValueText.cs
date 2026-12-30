using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Domain;
using Hasana.Domain.Capacity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The values of Custom fields and the durations summed from them, in the reader's language.</summary>
public static class FieldValueText
{
    /// <summary>What <paramref name="answer" /> reads as, an option by its name among <paramref name="options" />; null when it holds no value.</summary>
    public static string? ValueText(this IStringLocalizer<Strings> localizer, IFieldAnswer answer, IEnumerable<INamed> options) => answer switch
    {
        { Text: { } text } => text,
        { Number: { } number } => number.ToGroupedString(CultureInfo.CurrentCulture),
        { Date: { } date } => date.ToWholeDate(),
        { Seconds: { } seconds } => localizer.DurationText(seconds),
        _ => options.NameOf(answer.OptionId),
    };

    /// <summary><paramref name="seconds" /> in hours and minutes, such as "24h 30m", never in days.</summary>
    public static string DurationText(this IStringLocalizer<Strings> localizer, decimal seconds)
    {
        (long hours, long minutes) = Duration.Split(seconds);
        string inHours = localizer["DurationHours", hours.ToInvariantString()];
        string inMinutes = localizer["DurationMinutes", minutes.ToInvariantString()];
        if (hours == 0)
            return inMinutes;

        return minutes == 0 ? inHours : $"{inHours} {inMinutes}";
    }

    /// <summary><paramref name="amount" /> of <paramref name="measure" />: hours in hours and minutes, or a number to two decimals at most.</summary>
    public static string AmountText(this IStringLocalizer<Strings> localizer, WeeklyCapacityMeasure measure, decimal amount) =>
        measure.IsDuration ? localizer.DurationText(amount * Duration.SECONDS_IN_HOUR) : amount.ToCapacityText();
}
