using Hasana.Application.Filtering;
using Hasana.Domain.Search;

namespace Hasana.Application.Rules;

/// <summary>What the conditions of a Rule must be beyond a filter that can be run.</summary>
public static class RuleFilter
{
    /// <summary>Whether no condition of <paramref name="conditions" /> misses what it compares with, and no group is empty.</summary>
    public static bool IsComplete(FilterGroup conditions) => !conditions.IsEmpty && conditions.Conditions.All(IsComplete) && conditions.Groups.All(IsComplete);

    /// <summary>Whether a condition of <paramref name="conditions" /> compares with whoever reads, whom a Rule does not have.</summary>
    public static bool AsksForReader(FilterGroup conditions) => conditions.AllConditions().Any(condition =>
        FilterFields.ShapeOf(condition).ValueType is FilterValueType.Person or FilterValueType.Team && condition.Values.Contains(FilterValues.ME));

    /// <summary>Whether <paramref name="condition" /> has what it compares with.</summary>
    public static bool IsComplete(FilterCondition condition) =>
        FilterFields.IsUnary(condition.Operator) || FilterFields.KindOf(condition) switch
        {
            FilterFieldKind.Flag => true,
            FilterFieldKind.Text => condition.Values.Count > 0 && SearchFolding.Terms(condition.Values[0]).Count > 0,
            FilterFieldKind.Date => condition.Date is { } date && (date.Kind != RelativeDay.On || date.On is not null),
            FilterFieldKind.Number => condition.Number() is not null,
            _ => condition.Values.Count > 0 && condition.Values.TrueForAll(value => !string.IsNullOrWhiteSpace(value)),
        };
}
