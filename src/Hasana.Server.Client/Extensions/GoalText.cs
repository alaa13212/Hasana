using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words and figures that tell how a goal is measured.</summary>
public static class GoalText
{
    /// <summary><paramref name="amount" /> as plain text, such as "40%" or "1,200 SAR", the figure and the unit each isolated.</summary>
    public static LocalizedString AmountText(this IStringLocalizer<Strings> localizer, GoalAmount amount) => amount.Kind == GoalMeasureKind.Percentage
        ? localizer.PercentText(amount.Number)
        : localizer["GoalAmount", amount.Number.ToGroupedString(CultureInfo.CurrentCulture).Isolated(), amount.Unit.Isolated()];

    /// <summary><paramref name="percent" /> with its sign, such as "120%", isolated.</summary>
    public static LocalizedString PercentText(this IStringLocalizer<Strings> localizer, decimal percent)
    {
        LocalizedString words = localizer["GoalPercent", percent.ToGroupedString(CultureInfo.CurrentCulture)];
        return new LocalizedString(words.Name, words.Value.Isolated());
    }

    /// <summary>What <paramref name="measure" /> runs from and to, such as "0% to 100%"; the words for no measure when there is none.</summary>
    public static LocalizedString MeasureText(this IStringLocalizer<Strings> localizer, GoalMeasure measure) => measure.IsMeasured
        ? localizer["GoalMeasureSpan", localizer.AmountText(measure.AmountOf(measure.Start)), localizer.AmountText(measure.AmountOf(measure.Target))]
        : localizer[$"{nameof(GoalMeasureKind)}{measure.Kind}"];

    /// <summary>The words of <paramref name="key" /> that name a number box, followed by the unit of <paramref name="amount" /> once it has one.</summary>
    public static LocalizedString FieldName(this IStringLocalizer<Strings> localizer, string key, GoalAmount amount) => amount.Kind == GoalMeasureKind.Percentage
        ? localizer["GoalFieldInPercent", localizer[key]]
        : string.IsNullOrWhiteSpace(amount.Unit) ? localizer[key] : localizer["GoalFieldIn", localizer[key], amount.Unit.Isolated()];
}
