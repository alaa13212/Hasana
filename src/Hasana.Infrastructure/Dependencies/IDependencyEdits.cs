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

    /// <summary>Removes the dependency the form names, if the two tasks have it, under the same rule as <see cref="SetAsync" />.</summary>
    Task RemoveAsync(DependencyLinkForm form, CancellationToken cancellationToken);
}
