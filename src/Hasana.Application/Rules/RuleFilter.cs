using Hasana.Application.Filtering;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;

namespace Hasana.Application.Rules;

/// <summary>What the conditions of a Rule must be beyond a filter that can be run.</summary>
public static class RuleFilter
{
    /// <summary>Whether <paramref name="conditions" /> are a filter of tasks that can be run once whoever fills each Template role they name stands in its place.</summary>
    public static bool IsValid(FilterGroup conditions) => FilterRules.IsValid(conditions, canNameRoles: true) && conditions.Of == FilterOf.Tasks;

    /// <summary>The conditions a Rule keeps as <paramref name="text" />; null for none. Text that cannot be read gives a condition on a Custom field that is gone.</summary>
    public static FilterGroup? Read(string? text) =>
        text is null ? null : FilterAddress.Read(text, canNameRoles: true) ?? new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.CustomField, Operator = FilterOperator.IsNotEmpty }] };

    /// <summary>
    ///     Whether <paramref name="one" /> and <paramref name="other" /> ask the same. Two Custom fields or options called the same are the same unless both conditions keep an id
    ///     and the ids differ.
    /// </summary>
    public static bool IsSame(FilterGroup? one, FilterGroup? other) =>
        TextByName(one) == TextByName(other) && (one is null || other is null || one.AllConditions().Zip(other.AllConditions()).All(pair => IsSameField(pair.First, pair.Second)));

    /// <summary>Whether <paramref name="condition" /> of a Rule of <paramref name="holder" /> is marked <see cref="FilterCondition.IsUnavailable" />, or is on a Custom field whose id a Rule of a project does not keep.</summary>
    public static bool IsGone(FilterCondition condition, RuleHolder holder) => condition.IsUnavailable || holder.IsProject && condition is { Field: FilterField.CustomField, FieldId: null };

    /// <summary>Whether no condition of <paramref name="conditions" /> misses what it compares with, and no group is empty.</summary>
    public static bool IsComplete(FilterGroup conditions) => !conditions.IsEmpty && conditions.Conditions.All(IsComplete) && conditions.Groups.All(IsComplete);

    /// <summary>The conditions in <paramref name="conditions" /> that miss what they compare with, and the empty groups in it.</summary>
    public static IEnumerable<object> UnfinishedIn(FilterGroup conditions) =>
        conditions.Conditions.Where(condition => !IsComplete(condition)).Concat(conditions.Groups.SelectMany(inner => inner.IsEmpty ? [inner] : UnfinishedIn(inner)));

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

    private static string? TextByName(FilterGroup? conditions)
    {
        FilterGroup? named = conditions?.Copy();
        foreach (FilterCondition condition in named?.AllConditions() ?? [])
            (condition.FieldId, condition.OptionIds) = (null, null);

        return FilterAddress.Write(named);
    }

    private static bool IsSameField(FilterCondition one, FilterCondition other) =>
        IsSameId(one.FieldId, other.FieldId) && one.Values.TrueForAll(value => IsSameId(one.OptionIdOf(value), other.OptionIdOf(value)));

    private static bool IsSameId(long? one, long? other) => one is null || other is null || one == other;
}
