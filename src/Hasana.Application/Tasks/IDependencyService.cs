using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface IDependencyService
{
    /// <summary>
    ///     Makes a task wait on another, or blocks another, as the form says, or changes the type of the dependency the two already have.
    ///     Whoever may change either task and reads both may; refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ProjectChangeNotAllowed" />,
    ///     <see cref="Refusal.DependencyCycle" /> or <see cref="Refusal.DependencyLimitReached" />.
    /// </summary>
    Task SetDependencyAsync(DependencyForm form, CancellationToken cancellationToken);

    /// <summary>Removes a dependency the two tasks have, under the same rule as <see cref="SetDependencyAsync" />; refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.ProjectChangeNotAllowed" />.</summary>
    Task RemoveDependencyAsync(DependencyLinkForm form, CancellationToken cancellationToken);

    /// <summary>The tasks the caller may read, other than <see cref="LinkableQuery.TaskId" />, whose name has the words, by name, at most <see cref="LinkableQuery.MAX_COUNT" />; every task when there are no words. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<IReadOnlyList<SearchSuggestion>> FindLinkableAsync(LinkableQuery query, CancellationToken cancellationToken);
}
