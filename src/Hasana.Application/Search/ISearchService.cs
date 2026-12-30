using Hasana.Application.Refusals;
using Hasana.Domain.Search;
using Hasana.RemoteService;

namespace Hasana.Application.Search;

[RemoteService]
public interface ISearchService
{
    /// <summary>
    ///     Finds tasks and subtasks, projects, teams, people, Recorded decisions, goals and Forms taking answers having every word of the form, of which only the first <see cref="SearchFolding.MAX_SEARCH_TERMS" /> different ones count; with a filter or a scope, only the tasks passing it, words or none. With a number of a Report, only the tasks the caller's own reading of it counts now, the longest first.
    ///     Leaves out, and does not count, what the caller may not read, deleted items, deactivated people and unposted drafts; an Offered form is found whether or not the caller may read its project.
    ///     Refuses with <see cref="Refusal.SearchTooLong" />, <see cref="Refusal.InvalidFilter" />, <see cref="Refusal.ReportNumberNotShown" /> and as the Report does.
    /// </summary>
    Task<SearchResults> SearchAsync(SearchForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     What the typed value of an operator may mean: at most <see cref="SearchSuggestForm.MAX_COUNT" /> of the people, teams, projects, sections, tags, tasks or Forms the caller may read whose name matches, in name order; empty for an operator whose values need no lookup.
    ///     The name of a section or tag matches when it holds the whole typed text, any other when it has every typed word, counted as <see cref="SearchAsync" /> does.
    ///     Refuses with <see cref="Refusal.SearchTooLong" />.
    /// </summary>
    Task<IReadOnlyList<SearchSuggestion>> SuggestAsync(SearchSuggestForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     The names the filters, scope and number of a Report of <paramref name="form" /> give to the people, teams, projects, portfolios, sections, tags, tasks and Forms they point at,
    ///     the name of one that is gone or that the caller may not read left empty. Refuses with <see cref="Refusal.InvalidFilter" /> and <see cref="Refusal.ReportNumberNotShown" />.
    /// </summary>
    Task<SearchNames> NameAsync(SearchNameForm form, CancellationToken cancellationToken);
}
