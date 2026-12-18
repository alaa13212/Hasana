using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>What each field of a filter takes and how it may be compared.</summary>
public static class FilterFields
{
    /// <summary>The kind of answer <paramref name="condition" /> compares with.</summary>
    public static FilterFieldKind KindOf(FilterCondition condition) => condition.Field switch
    {
        FilterField.Name or FilterField.Description => FilterFieldKind.Text,
        FilterField.RoundCount or FilterField.ReviewWaitDays or FilterField.ManualPushCount => FilterFieldKind.Number,
        FilterField.DueDate or FilterField.OriginalDueDate or FilterField.RequestedDate or FilterField.CreatedOn or FilterField.CompletedOn => FilterFieldKind.Date,
        FilterField.Late or FilterField.StaleApprovals => FilterFieldKind.Flag,
        FilterField.Status or FilterField.ReviewState or FilterField.DueVersusRequested or FilterField.WhoMustAct => FilterFieldKind.Fixed,
        FilterField.CustomField => condition.CustomKind switch
        {
            CustomFieldKind.Number => FilterFieldKind.Number,
            CustomFieldKind.Dropdown => FilterFieldKind.Choice,
            _ => FilterFieldKind.Text,
        },
        _ => FilterFieldKind.Choice,
    };

    /// <summary>The comparisons offered for <paramref name="condition" />, the default first.</summary>
    public static IReadOnlyList<FilterOperator> OperatorsOf(FilterCondition condition) => KindOf(condition) switch
    {
        FilterFieldKind.Text => [FilterOperator.Contains, FilterOperator.DoesNotContain, FilterOperator.IsEmpty, FilterOperator.IsNotEmpty],
        FilterFieldKind.Number => [FilterOperator.Is, FilterOperator.IsNot, FilterOperator.AtLeast, FilterOperator.AtMost, .. EmptinessOf(condition.Field == FilterField.CustomField)],
        FilterFieldKind.Date => [FilterOperator.Is, FilterOperator.Before, FilterOperator.After, FilterOperator.OnOrBefore, FilterOperator.OnOrAfter, FilterOperator.IsEmpty, FilterOperator.IsNotEmpty],
        FilterFieldKind.Choice => [FilterOperator.Is, FilterOperator.IsNot, FilterOperator.IsEmpty, FilterOperator.IsNotEmpty],
        FilterFieldKind.Fixed => [FilterOperator.Is, FilterOperator.IsNot],
        _ => [FilterOperator.Is],
    };

    /// <summary>Whether <paramref name="filterOperator" /> compares with nothing.</summary>
    public static bool IsUnary(FilterOperator filterOperator) => filterOperator is FilterOperator.IsEmpty or FilterOperator.IsNotEmpty;

    private static IEnumerable<FilterOperator> EmptinessOf(bool canBeEmpty) => canBeEmpty ? [FilterOperator.IsEmpty, FilterOperator.IsNotEmpty] : [];
}
