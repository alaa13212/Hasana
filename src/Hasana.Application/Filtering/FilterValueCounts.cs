namespace Hasana.Application.Filtering;

/// <summary>How many tasks a project's page would show with each value of a field alone in that field.</summary>
/// <param name="Values">The counts by value as a condition names it, an option in lower case, <see cref="FilterValues.ME" /> among them; the Forms the reader may not see named are together under 0.</param>
/// <param name="Dates">The counts of the dates asked for.</param>
public sealed record FilterValueCounts(IReadOnlyDictionary<string, int> Values, IReadOnlyList<FilterDateCount> Dates)
{
    /// <summary>The answer when counting took too long.</summary>
    public static FilterValueCounts Unknown { get; } = new(new Dictionary<string, int>(), []) { IsUnknown = true };

    /// <summary>Whether counting took too long and there are no counts.</summary>
    public bool IsUnknown { get; init; }

    /// <summary>The count of having no value.</summary>
    public int None { get; init; }

    /// <summary>The count of each value that is not among <see cref="Values" />.</summary>
    public int Others { get; init; }

    /// <summary>Whether the tasks of each value of the field of <paramref name="condition" /> are counted.</summary>
    public static bool IsCounted(FilterCondition condition) =>
        FilterFields.Of(condition.Field) == FilterOf.Tasks
        && condition.Field is not (FilterField.WhoMustAct or FilterField.Project or FilterField.RelatedTo or FilterField.Blocked or FilterField.Blocking)
        && FilterFields.KindOf(condition) is FilterFieldKind.Choice or FilterFieldKind.Fixed or FilterFieldKind.Flag or FilterFieldKind.Date;

    /// <summary>The counts of the values that tasks have, as <paramref name="held" /> numbers them.</summary>
    public static FilterValueCounts OfHeld(HeldValueNumbers held) =>
        new(held.ByValue.ToDictionary(value => value.Key, value => value.Value + held.Always), []) { None = held.None + held.Always, Others = held.Always };

    /// <summary>The <paramref name="counts" /> of <paramref name="asked" />, each a condition on one value, in their order.</summary>
    public static FilterValueCounts OfAsked(IReadOnlyList<FilterCondition> asked, IReadOnlyList<int> counts)
    {
        List<(FilterCondition Asked, int Count)> counted = asked.Zip(counts).ToList();
        return new FilterValueCounts(
            counted.Where(item => KeyOf(item.Asked) is not null).ToDictionary(item => KeyOf(item.Asked)!, item => item.Count),
            counted.Where(item => item.Asked.Date is not null).Select(item => new FilterDateCount(item.Asked.Date!, item.Count)).ToList())
        { None = counted.Where(item => IsNone(item.Asked)).Sum(item => item.Count) };
    }

    /// <summary>The count of the one value <paramref name="asked" /> asks for.</summary>
    public int Of(FilterCondition asked)
    {
        if (IsNone(asked))
            return None;

        return asked.Date is { } date ? Dates.FirstOrDefault(counted => counted.Date.IsSameAs(date))?.Count ?? 0 : Values.GetValueOrDefault(KeyOf(asked)!, Others);
    }

    private static bool IsNone(FilterCondition asked) => asked.HasNone || asked.Operator == FilterOperator.IsEmpty;

    /// <summary>What <see cref="Values" /> has the value under; null for a date and for none.</summary>
    private static string? KeyOf(FilterCondition asked) => FilterFields.ShapeOf(asked) switch
    {
        { Kind: FilterFieldKind.Date } => null,
        { Kind: FilterFieldKind.Flag } => asked.IsNo ? "no" : "yes",
        { ValueType: FilterValueType.Option } => asked.Values.FirstOrDefault()?.ToLowerInvariant(),
        _ => asked.Values.FirstOrDefault(),
    };
}
