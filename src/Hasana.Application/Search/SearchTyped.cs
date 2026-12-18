using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>Typed search text split into the words left to search for and the conditions its operators stand for.</summary>
public sealed record SearchTyped(string Words, IReadOnlyList<FilterCondition> Conditions)
{
    /// <summary><paramref name="where" /> with the conditions added, all of which have to hold; <paramref name="where" /> as it is when there are none.</summary>
    public FilterGroup? Within(FilterGroup? where) => Conditions.Count == 0 ? where : (where ?? new FilterGroup()).With(Conditions);
}
