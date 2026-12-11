using Hasana.Application.Refusals;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Whether the caller works on a team's projects.</summary>
internal interface IProjectAccess
{
    /// <summary>Whether the caller works on the projects of <paramref name="teamId" />.</summary>
    Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.ProjectChangeNotAllowed" /> unless the caller works on the projects of <paramref name="teamId" />.</summary>
    Task RequireWorkAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Whether the caller works on the projects of at least one team.</summary>
    Task<bool> CanWorkOnAnyAsync(CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.ProjectChangeNotAllowed" /> unless the caller works on the projects of at least one team.</summary>
    Task RequireWorkOnAnyAsync(CancellationToken cancellationToken);

    /// <summary>The project with <paramref name="projectId" /> and its team; refuses with <see cref="Refusal.UnknownProject" /> unless the caller may read it.</summary>
    Task<Project> RequireReadAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireReadAsync" />, then as <see cref="RequireWorkAsync" /> for the team that owns the project.</summary>
    Task RequireWorkOnProjectAsync(long projectId, CancellationToken cancellationToken);
}
