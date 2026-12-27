using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Application.Goals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words and figures that tell how a goal is measured.</summary>
public static class GoalText
{
    /// <summary><paramref name="amount" /> as plain text, such as "40%" or "1,200 SAR", the figure and the unit each isolated; an average in whole percent, a begun one left out; a number whose unit is blank is the figure alone.</summary>
    public static LocalizedString AmountText(this IStringLocalizer<Strings> localizer, GoalAmount amount)
    {
        if (!amount.Kind.HasUnit())
            return localizer.PercentText(amount.Kind.IsAverage() ? decimal.Floor(amount.Number) : amount.Number);

        return string.IsNullOrWhiteSpace(amount.Unit)
            ? new LocalizedString("GoalAmount", amount.Number.ToGroupedString(CultureInfo.CurrentCulture).Isolated())
            : localizer["GoalAmount", amount.Number.ToGroupedString(CultureInfo.CurrentCulture).Isolated(), amount.Unit.Isolated()];
    }

    /// <summary><paramref name="percent" /> with its sign, such as "120%", isolated.</summary>
    public static LocalizedString PercentText(this IStringLocalizer<Strings> localizer, decimal percent)
    {
        LocalizedString words = localizer["GoalPercent", percent.ToGroupedString(CultureInfo.CurrentCulture)];
        return new LocalizedString(words.Name, words.Value.Isolated());
    }

    /// <summary>The words for the goals that <paramref name="filter" /> leaves.</summary>
    public static LocalizedString FilterName(this IStringLocalizer<Strings> localizer, GoalStatusFilter filter) => filter switch
    {
        GoalStatusFilter.NoStatus => localizer["NoGoalStatus"],
        GoalStatusFilter.Overdue => localizer["GoalOverdue"],
        _ => localizer[EnumStringExtensions.KeyOf(filter.ToStatus()!.Value)],
    };

    /// <summary>What <paramref name="measure" /> runs from and to, such as "0% to 100%"; after the way for a sum, and the way alone for an average or no measure.</summary>
    public static LocalizedString MeasureText(this IStringLocalizer<Strings> localizer, GoalMeasure measure)
    {
        LocalizedString way = localizer[EnumStringExtensions.KeyOf(measure.Kind)];
        if (!measure.Kind.HasEnds())
            return way;

        LocalizedString span = localizer["GoalMeasureSpan", localizer.AmountText(measure.AmountOf(measure.Start)), localizer.AmountText(measure.AmountOf(measure.Target))];
        return measure.Kind.IsByHand() ? span : localizer["GoalMeasureWay", way, span];
    }

    /// <summary>The words of <paramref name="key" /> that name a number box, followed by the unit of <paramref name="amount" /> once it has one.</summary>
    public static LocalizedString FieldName(this IStringLocalizer<Strings> localizer, string key, GoalAmount amount) => !amount.Kind.HasUnit()
        ? localizer["GoalFieldInPercent", localizer[key]]
        : string.IsNullOrWhiteSpace(amount.Unit) ? localizer[key] : localizer["GoalFieldIn", localizer[key], amount.Unit.Isolated()];
}
