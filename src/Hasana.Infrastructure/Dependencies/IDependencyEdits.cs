using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Dependencies;

/// <summary>Adds, retypes and removes one dependency, within an open change holding both its tasks.</summary>
internal interface IDependencyEdits
{
    /// <summary>
    ///     Adds or retypes the dependency the form names, for whoever may change either task and reads both; answers it when it was added or retyped, null when
    ///     it already was so. Refuses as <see cref="IDependencyService.SetDependencyAsync" /> does, with <see cref="Refusal.DependencyCycle" /> among them.
    /// </summary>
    Task<Dependency?> SetAsync(DependencyForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells the assignee of the blocked task of <paramref name="set" />, which <see cref="SetAsync" /> answered and whose shift is done, unless they made it, that
    ///     it now waits on an open task, or is in conflict with it; nothing unless it is finish to start with both tasks open. A shift of the blocked task under
    ///     <paramref name="token" /> that holds its notices holds this one too, in place of one an earlier shift still holds for the same two tasks.
    /// </summary>
    Task TellWaitingAsync(Dependency set, Guid? token, CancellationToken cancellationToken);

    /// <summary>
    ///     Tells what <see cref="TellWaitingAsync" /> left waiting with <paramref name="shift" />, as the dependency and its tasks are now, and takes it off the shift;
    ///     nothing once the dependency is gone, and while either task is closed it stays with the shift.
    /// </summary>
    Task TellHeldWaitingAsync(DateChange shift, CancellationToken cancellationToken);

    /// <summary>Removes the dependency the form names, if the two tasks have it, under the same rule as <see cref="SetAsync" />.</summary>
    Task RemoveAsync(DependencyLinkForm form, CancellationToken cancellationToken);
}
