using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Search;

[RemoteService]
public interface ISearchService
{
    /// <summary>
    ///     Finds tasks and subtasks, projects, teams and people having every word of the form, wherever in a task's texts each one stands.
    ///     Leaves out, and does not count, what the caller may not read, deleted items, deactivated people and unposted drafts.
    ///     Refuses with <see cref="Refusal.SearchTooLong" />.
    /// </summary>
    Task<SearchResults> SearchAsync(SearchForm form, CancellationToken cancellationToken);
}
