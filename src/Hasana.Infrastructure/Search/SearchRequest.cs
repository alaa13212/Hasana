using System.Linq.Expressions;
using Hasana.Application.Search;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Search;

/// <summary>A search as it runs: what the searcher may read, the words to find, the kind to show or null for every kind, how many results of a kind to show after skipping <c>Skip</c>, and the further test a found task passes, null for none.</summary>
internal readonly record struct SearchRequest(ReadScope Scope, IReadOnlyList<SearchTerm> Terms, SearchKind? Kind, int Take, Expression<Func<TaskItem, bool>>? Passes = null, int Skip = 0)
{
    /// <summary>Whether each task found says where it has a word its name lacks.</summary>
    public bool ShouldExcerpt { get; init; }

    /// <summary>Whether the search shows results of <paramref name="kind" />.</summary>
    public bool Includes(SearchKind kind) => Kind is null || Kind == kind;
}
