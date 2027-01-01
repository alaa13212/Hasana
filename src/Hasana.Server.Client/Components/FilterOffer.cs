using System.Globalization;
using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>What the filter of a page that narrows what it has read offers, for which the server is asked nothing.</summary>
public sealed record FilterOffer(FilterOf Of, FilterChoices Choices, IReadOnlyList<FilterField> Fields)
{
    /// <summary>How many the page would show with a filter.</summary>
    public required Func<FilterGroup, int> CountOf { get; init; }

    /// <summary>The filter <paramref name="text" /> names, marked as <see cref="Mark" /> does; null for none and for one the page cannot be narrowed by.</summary>
    public FilterGroup? Read(string? text)
    {
        if (FilterAddress.Read(text) is not { } filter || filter.Of != Of)
            return null;

        Mark(filter);
        return filter;
    }

    /// <summary>Marks the conditions of <paramref name="filter" /> that name only people or teams the page knows nothing of, and the others not.</summary>
    public void Mark(FilterGroup filter)
    {
        foreach (FilterCondition condition in filter.AllConditions())
            condition.IsUnavailable = IsUnknown(condition);
    }

    /// <summary>How many the page would show with <paramref name="condition" /> in place of what <paramref name="filter" /> asks of its field.</summary>
    public int CountWith(FilterGroup? filter, FilterCondition condition)
    {
        FilterGroup rest = filter ?? new FilterGroup { Of = Of };
        return CountOf(new FilterGroup { Of = Of, IsAny = rest.IsAny, Conditions = [.. rest.Conditions.Where(other => !other.IsOnFieldOf(condition)), condition], Groups = rest.Groups });
    }

    private bool IsUnknown(FilterCondition condition)
    {
        FilterValueType type = FilterFields.ShapeOf(condition).ValueType;
        return type is FilterValueType.Person or FilterValueType.Team && condition is { HasNone: false, Values.Count: > 0 } && !condition.Values.Exists(value => IsKnown(type, value));
    }

    private bool IsKnown(FilterValueType type, string value) =>
        value == FilterValues.ME ? type == FilterValueType.Person : long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && Choices.NameOf(type, id) is not null;
}
