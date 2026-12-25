using Hasana.Application.Refusals;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>What the caller may do to a team's projects.</summary>
internal interface IProjectAccess
{
    /// <summary>Whether the caller works on the projects of <paramref name="teamId" />.</summary>
    Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="teamIds" /> whose projects the caller works on.</summary>
    Task<IReadOnlySet<long>> WorkedAmongAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="teamIds" /> whose Intake the caller triages as a Dispatcher.</summary>
    Task<IReadOnlySet<long>> DispatchedAmongAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken);

    /// <summary>Whether the caller leads <paramref name="teamId" />, as its lead or the lead of a team above it.</summary>
    Task<bool> CanLeadAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Whether the caller dispatches <paramref name="teamId" />, as its lead or a Dispatcher, or that of a team above it.</summary>
    Task<bool> CanDispatchAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.ProjectChangeNotAllowed" /> unless the caller works on the projects of <paramref name="teamId" />.</summary>
    Task RequireWorkAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.UnknownTeam" /> when no team has <paramref name="teamId" />, with <see cref="Refusal.TeamRetired" /> when that team is retired, then as <see cref="RequireWorkAsync" />: what a new project of the team needs.</summary>
    Task RequireCreateAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The project with <paramref name="projectId" /> and its team; refuses with <see cref="Refusal.UnknownProject" /> unless the caller may read it.</summary>
    Task<Project> RequireReadAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireReadAsync" />, then as <see cref="RequireWorkAsync" /> for the team that owns the project; returns the project.</summary>
    Task<Project> RequireWorkOnProjectAsync(long projectId, CancellationToken cancellationToken);
}
