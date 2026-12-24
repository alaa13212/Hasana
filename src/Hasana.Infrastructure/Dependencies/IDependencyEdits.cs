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
    ///     Tells the assignee of the blocked task of <paramref name="set" />, a dependency <see cref="SetAsync" /> answered, unless they made it, that it now waits
    ///     on a task that is still open, saying so in conflict when the dates are now; nothing unless it is finish to start with both tasks open. Called once the
    ///     dependency's shift is done; when that moved the blocked task under <paramref name="token" /> and holds its notices, this one waits with them.
    /// </summary>
    Task TellWaitingAsync(Dependency set, Guid? token, CancellationToken cancellationToken);

    /// <summary>Tells what <see cref="TellWaitingAsync" /> left waiting with <paramref name="shift" />, as the dependency and its tasks are now; nothing once the dependency is gone.</summary>
    Task TellHeldWaitingAsync(DateChange shift, CancellationToken cancellationToken);

    /// <summary>Removes the dependency the form names, if the two tasks have it, under the same rule as <see cref="SetAsync" />.</summary>
    Task RemoveAsync(DependencyLinkForm form, CancellationToken cancellationToken);
}
