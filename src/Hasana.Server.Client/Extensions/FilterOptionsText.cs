using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The values the filter menu offers for a field, and what the menu says is asked of it.</summary>
public static class FilterOptionsText
{
    private static readonly IReadOnlyList<RelativeDay> PERIODS =
    [
        RelativeDay.Today, RelativeDay.Tomorrow, RelativeDay.ThisWeek, RelativeDay.NextWeek, RelativeDay.ThisMonth, RelativeDay.NextMonth, RelativeDay.Yesterday, RelativeDay.LastWeek, RelativeDay.LastMonth,
    ];

    private static readonly IReadOnlyList<RelativeDay> SPANS = [RelativeDay.NextDays, RelativeDay.LastDays];

    private static readonly IReadOnlyList<RelativeDay> COUNTED = [.. SPANS, RelativeDay.DaysAhead, RelativeDay.DaysAgo];

    /// <summary>The values offered for the field of <paramref name="condition" />; none for one whose words, number or tasks are typed.</summary>
    public static IReadOnlyList<FilterValueOption> OptionsOf(this IStringLocalizer<Strings> localizer, FilterCondition condition, FilterEditorSetup setup) => FilterFields.KindOf(condition) switch
    {
        FilterFieldKind.Flag => [localizer.FlagOption(false), localizer.FlagOption(true)],
        FilterFieldKind.Date => [.. PERIODS.Select(localizer.PeriodOption), localizer.NoDateOption(), .. SPANS.Select(localizer.PeriodOption)],
        FilterFieldKind.Choice or FilterFieldKind.Fixed => localizer.ValuesOf(condition, setup).Select(item => ListedOption(item)).ToList(),
        _ => [],
    };

    /// <summary>The next and last <paramref name="count" /> days and the days that many ahead and ago.</summary>
    public static IEnumerable<FilterValueOption> CountedOptions(this IStringLocalizer<Strings> localizer, int count) =>
        COUNTED.Select(kind => localizer.DayOption(new FilterDate { Kind = kind, Count = Math.Min(count, FilterDate.MAX_COUNT) }, null) with { OtherWords = count.ToString(CultureInfo.CurrentCulture) });

    /// <summary>The value that is <paramref name="date" /> itself, as read today by <paramref name="calendar" />.</summary>
    public static FilterValueOption DayOption(this IStringLocalizer<Strings> localizer, FilterDate date, WorkingCalendar? calendar) =>
        new($"{date.Kind}-{date.Count.ToString(CultureInfo.InvariantCulture)}-{date.On?.ToString("O", CultureInfo.InvariantCulture)}".TrimEnd('-'), localizer.DateText(date, calendar))
        {
            IsIn = condition => !FilterFields.IsUnary(condition.Operator) && condition.Date?.IsSameAs(date) == true,
            PutIn = condition => condition.Ask(date),
        };

    /// <summary>What <paramref name="conditions" />, all on one field, ask of it in a few words; null for nothing.</summary>
    public static string? AskedOf(this IStringLocalizer<Strings> localizer, IEnumerable<FilterCondition> conditions, (FilterEditorSetup Setup, WorkingCalendar? Calendar) naming)
    {
        List<string> asked = conditions.Where(condition => !condition.IsUnanswered).Select(condition => localizer.AskedOf(condition, naming)).ToList();
        return asked.Count == 0 ? null : localizer.ListOf(asked);
    }

    /// <summary>Has <paramref name="condition" /> ask for <paramref name="date" />, compared as it was.</summary>
    public static void Ask(this FilterCondition condition, FilterDate date)
    {
        condition.Date = date;
        if (FilterFields.IsUnary(condition.Operator))
            condition.Operator = FilterOperator.Is;
    }

    private static string AskedOf(this IStringLocalizer<Strings> localizer, FilterCondition condition, (FilterEditorSetup Setup, WorkingCalendar? Calendar) naming)
    {
        if (FilterFields.IsUnary(condition.Operator))
            return condition.IsWithoutDate() ? localizer["FilterNoDate"] : localizer.Name(condition.Operator);

        string values = localizer.AskedValuesOf(condition, naming);
        return condition.Operator is FilterOperator.Is or FilterOperator.Contains ? values : $"{localizer.Name(condition.Operator)} {values}";
    }

    private static string AskedValuesOf(this IStringLocalizer<Strings> localizer, FilterCondition condition, (FilterEditorSetup Setup, WorkingCalendar? Calendar) naming)
    {
        IReadOnlyList<string> picked = condition.PickedKeys();
        return FilterFields.ShapeOf(condition).ValueType switch
        {
            FilterValueType.Date => localizer.DateText(condition.Date!, naming.Calendar),
            FilterValueType.Duration => localizer.DurationText(condition.Number() ?? 0),
            FilterValueType.Words or FilterValueType.Number => picked[0].Isolated(),
            FilterValueType.Task => localizer["FilterTasksPicked".PluralKey(picked.Count), picked.Count],
            FilterValueType.Flag => localizer.FlagOption(condition.IsNo).Text,
            _ => localizer.ListOf(localizer.PickedTexts(condition, naming.Setup).DefaultIfEmpty(localizer["FilterUnavailable"])),
        };
    }

    private static IEnumerable<string> PickedTexts(this IStringLocalizer<Strings> localizer, FilterCondition condition, FilterEditorSetup setup) =>
        localizer.OptionsOf(condition, setup).Where(option => option.IsIn(condition)).Select(option => option.Text);

    private static bool IsWithoutDate(this FilterCondition condition) => condition.Operator == FilterOperator.IsEmpty && FilterFields.KindOf(condition) == FilterFieldKind.Date;

    private static FilterValueOption FlagOption(this IStringLocalizer<Strings> localizer, bool isNo) => new(isNo ? "no" : "yes", localizer[isNo ? "FilterNo" : "FilterYes"])
    {
        IsIn = condition => condition.IsNo == isNo,
        PutIn = condition => condition.IsNo = isNo,
    };

    private static FilterValueOption PeriodOption(this IStringLocalizer<Strings> localizer, RelativeDay kind) => new(kind.ToString(), localizer.Name(kind))
    {
        IsIn = condition => !FilterFields.IsUnary(condition.Operator) && condition.Date?.Kind == kind,
        PutIn = condition => condition.Ask(FilterDate.Of(kind)),
    };

    private static FilterValueOption NoDateOption(this IStringLocalizer<Strings> localizer) => new(FilterPickExtensions.NONE_KEY, localizer["FilterNoDate"])
    {
        IsIn = IsWithoutDate,
        PutIn = condition => (condition.Operator, condition.Date) = (FilterOperator.IsEmpty, null),
    };

    private static FilterValueOption ListedOption(ChecklistItem item) => new(item.Key, item.Text)
    {
        IsIn = condition => condition.PickedKeys().Contains(item.Key),
        PutIn = condition => condition.Pick([.. condition.PickedKeys().Where(key => key != item.Key), item.Key]),
        TakeOut = condition => condition.Toggle(item.Key),
    };
}
