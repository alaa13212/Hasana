using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>Typed search text split into the words left to search for, the conditions its operators stand for and the kind a typed switch picks, null for none.</summary>
public sealed record SearchTyped(string Words, IReadOnlyList<FilterCondition> Conditions, FilterOf? Switched = null)
{
    /// <summary>
    ///     <paramref name="where" /> with the conditions added, all of which have to hold; <paramref name="where" /> as it is when there are none. A switch to the other
    ///     kind than <paramref name="where" /> is of drops its conditions.
    /// </summary>
    public FilterGroup? Within(FilterGroup? where)
    {
        FilterOf current = where?.Of ?? FilterOf.Tasks;
        if (Switched is { } switched && switched != current)
            return new FilterGroup { Of = switched, Conditions = [.. Conditions] };

        return Conditions.Count == 0 ? where : (where ?? new FilterGroup()).With(Conditions);
    }
}
