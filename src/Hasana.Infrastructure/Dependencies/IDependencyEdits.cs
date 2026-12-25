using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Dependencies;

/// <summary>Adds, retypes and removes dependencies, within an open change holding their tasks, in the same queries however many there are; no two forms of a call name the same dependency.</summary>
internal interface IDependencyEdits
{
    /// <summary>
    ///     Adds or retypes the dependency each form names, in their order, for whoever may change either task and reads both; answers those added or retyped, with their
    ///     tasks loaded, leaving out those that already were so. Refuses as <see cref="IDependencyService.SetDependencyAsync" /> does, with <see cref="Refusal.DependencyCycle" /> among them.
    /// </summary>
    Task<IReadOnlyList<Dependency>> SetAsync(IReadOnlyCollection<DependencyForm> forms, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the assignee of the blocked task of each of <paramref name="set" />, which <see cref="SetAsync" /> answered and whose shift is done, unless they made it,
    ///     that it now waits on an open task, or is in conflict with it; nothing unless it is finish to start with both tasks open. A shift of the blocked task under
    ///     <paramref name="token" /> that holds its notices holds this one too, in place of one an earlier shift still holds for the same two tasks.
    /// </summary>
    Task TellWaitingAsync(IReadOnlyCollection<Dependency> set, Guid? token, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells what <see cref="TellWaitingAsync" /> left waiting with <paramref name="shift" />, as the dependency and its tasks are now, and takes it off the shift;
    ///     nothing once the dependency is gone, and while either task is closed it stays with the shift.
    /// </summary>
    Task TellHeldWaitingAsync(DateChange shift, CancellationToken cancellationToken);

    /// <summary>Removes the dependency each form names, if its two tasks have it, under the same rule as <see cref="SetAsync" />.</summary>
    Task RemoveAsync(IReadOnlyCollection<DependencyLinkForm> forms, CancellationToken cancellationToken);
}
