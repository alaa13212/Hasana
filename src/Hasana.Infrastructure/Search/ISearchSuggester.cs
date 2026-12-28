using Hasana.Application.Search;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Search;

/// <summary>Finds the people, teams, projects, sections, tags, tasks and Forms a typed operator value may mean, among those the searcher may read.</summary>
internal interface ISearchSuggester
{
    /// <summary>At most <see cref="SearchSuggestForm.MAX_COUNT" /> things the typed text of <paramref name="form" /> may name, in name order.</summary>
    Task<IReadOnlyList<SearchSuggestion>> SuggestAsync(SearchSuggestForm form, ReadScope scope, CancellationToken cancellationToken);
}
