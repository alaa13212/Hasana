using Hasana.Application.Teams;

namespace Hasana.Infrastructure.Teams;

/// <summary>Finds what keeps a team from being deleted or retired.</summary>
internal interface ITeamHindrances
{
    /// <summary>What is in the way of <paramref name="removal" /> of the team with <paramref name="teamId" />, naming what the caller may read; empty when nothing is.</summary>
    Task<IReadOnlyList<TeamHindrance>> FindAsync(long teamId, TeamRemoval removal, CancellationToken cancellationToken);
}
