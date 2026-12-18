using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>Typed search text split into the words left to search for and the conditions its operators stand for.</summary>
public sealed record SearchTyped(string Words, IReadOnlyList<FilterCondition> Conditions);
