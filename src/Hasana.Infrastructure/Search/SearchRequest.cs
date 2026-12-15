using Hasana.Domain.Search;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Search;

/// <summary>A search as it runs: what the searcher may read, the words to find and how many results of a kind to show.</summary>
internal readonly record struct SearchRequest(ReadScope Scope, IReadOnlyList<SearchTerm> Terms, int Take);
