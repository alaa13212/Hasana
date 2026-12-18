using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Search;

[RemoteService]
public interface ISearchService
{
    /// <summary>
    ///     Finds tasks and subtasks, projects, teams and people having every word of the form; with a filter, only the tasks passing it, words or none.
    ///     Leaves out, and does not count, what the caller may not read, deleted items, deactivated people and unposted drafts.
    ///     Refuses with <see cref="Refusal.SearchTooLong" /> and <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task<SearchResults> SearchAsync(SearchForm form, CancellationToken cancellationToken);
}
