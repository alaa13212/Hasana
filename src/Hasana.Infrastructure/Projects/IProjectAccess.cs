using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Projects;

/// <summary>Whether the caller works on a team's projects.</summary>
internal interface IProjectAccess
{
    /// <summary>Whether the caller works on the projects of <paramref name="teamId" />.</summary>
    Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.ProjectChangeNotAllowed" /> unless the caller works on the projects of <paramref name="teamId" />.</summary>
    Task RequireWorkAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses with <see cref="Refusal.UnknownProject" /> unless the caller may read the project with <paramref name="projectId" />,
    ///     then as <see cref="RequireWorkAsync" /> for the team that owns it.
    /// </summary>
    Task RequireWorkOnProjectAsync(long projectId, CancellationToken cancellationToken);
}
