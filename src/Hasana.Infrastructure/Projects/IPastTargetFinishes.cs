using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Tells the Project owner and the owning team's lead, once for each Target finish, of a Delivery project that passed it while open.</summary>
internal interface IPastTargetFinishes
{
    /// <summary>Tells of <paramref name="project" />, held by the caller's open change, when the change left it past a Target finish nobody was told of; the caller is not told.</summary>
    Task TellIfChangedPastAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="project" />, held by the caller's open change, is past a Target finish nobody was told of, which counts as told from then on; whoever asks tells of it.</summary>
    Task<bool> TakeNewsAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Tells of <paramref name="project" />, held by a job's open change, when time took it past a Target finish nobody was told of.</summary>
    Task TellIfPassedAsync(Project project, CancellationToken cancellationToken);
}
