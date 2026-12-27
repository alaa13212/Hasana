using Hasana.Application.People;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Projects;

/// <summary>Who may be the Project owner of a team's projects: active people who work on them.</summary>
internal interface IProjectOwners
{
    /// <summary>
    ///     Holds the person with <paramref name="personId" /> until the open transaction ends and refuses with <see cref="Refusal.UnknownPerson" /> unless they are active and
    ///     with <see cref="Refusal.ProjectOwnerNotInTeam" /> unless they may own a project of the team with <paramref name="teamId" />.
    /// </summary>
    Task RequireAsync(long personId, long teamId, CancellationToken cancellationToken);

    /// <summary>Whether the person with <paramref name="personId" /> may own a project of the team with <paramref name="teamId" />.</summary>
    Task<bool> MayOwnAsync(long personId, long teamId, CancellationToken cancellationToken);

    /// <summary>The people who may own a project of the team with <paramref name="teamId" />, by name.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadCandidatesAsync(long teamId, CancellationToken cancellationToken);
}
