using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface IDependencyService
{
    /// <summary>
    ///     Makes a task wait on another, or blocks another, as the form says, or retypes the dependency the two have, shifting the blocked task and its
    ///     dependents when it now overlaps; answers what moved with the token that undoes the shifts. Whoever may change either task and reads both may.
    /// </summary>
    /// <remarks>Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.DependencyCycle" /> or <see cref="Refusal.DependencyLimitReached" />.</remarks>
    Task<DateChangeResult> SetDependencyAsync(DependencyForm form, CancellationToken cancellationToken);

    /// <summary>Removes a dependency the two tasks have, under the same rule as <see cref="SetDependencyAsync" />; refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task RemoveDependencyAsync(DependencyLinkForm form, CancellationToken cancellationToken);

    /// <summary>The tasks the caller may read, other than <see cref="LinkableQuery.TaskId" />, whose name has the words, by name, at most <see cref="LinkableQuery.MAX_COUNT" />; every task when there are no words. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<IReadOnlyList<SearchSuggestion>> FindLinkableAsync(LinkableQuery query, CancellationToken cancellationToken);
}
