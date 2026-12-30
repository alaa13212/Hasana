using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.SavedSearches;

namespace Hasana.Application.SavedSearches;

/// <summary>A saved search with what it holds.</summary>
/// <param name="IsOwn">Whether the reader owns it, and so may change, rename and delete it.</param>
public sealed record SavedSearchSummary(long Id, string Name, SearchQuery Search, bool IsOwn)
{
    /// <summary>What the saved search's link names it by.</summary>
    public required Guid LinkKey { get; init; }

    /// <summary>Whether <paramref name="query" /> has the words, filter, scope and number of a Report this saved search holds.</summary>
    public bool Holds(SearchQuery query) =>
        Search.Text == query.Text && FilterAddress.Write(Search.Where) == FilterAddress.Write(query.Where) && Search.Scope == query.Scope && Search.Report == query.Report;

    /// <summary>The summary of <paramref name="search" /> for the person with <paramref name="readerId" />.</summary>
    public static SavedSearchSummary From(SavedSearch search, long readerId) =>
        new(search.Id, search.Name, SearchQuery.From(search), search.OwnerId == readerId) { LinkKey = search.LinkKey };
}
