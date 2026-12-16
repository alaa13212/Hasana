using Hasana.Application.Search;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Search;

/// <summary>A search as it runs: what the searcher may read, the words to find, the kind to show or null for every kind, and how many results of a kind to show.</summary>
internal readonly record struct SearchRequest(ReadScope Scope, IReadOnlyList<SearchTerm> Terms, SearchKind? Kind, int Take)
{
    /// <summary>Whether the search shows results of <paramref name="kind" />.</summary>
    public bool Includes(SearchKind kind) => Kind is null || Kind == kind;
}
