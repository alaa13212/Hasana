using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>What a standing in the workspace allows in teams, including the rights that flow down from teams above.</summary>
internal static class TeamRightsExtensions
{
    /// <summary>What <paramref name="standing" /> allows in the team with <paramref name="teamId" />.</summary>
    public static async Task<TeamRights> ReadRightsAsync(this HasanaDbContext db, WorkspaceStanding standing, long teamId, CancellationToken cancellationToken) =>
        (await db.ReadRightsAsync(standing, [teamId], cancellationToken))[teamId];

    /// <summary>What <paramref name="standing" /> allows in each of <paramref name="teamIds" />, by team id.</summary>
    public static async Task<Dictionary<long, TeamRights>> ReadRightsAsync(this HasanaDbContext db, WorkspaceStanding standing, IEnumerable<long> teamIds, CancellationToken cancellationToken) =>
        (await db.ReadTeamTreeAsync(cancellationToken)).RightsInEach(teamIds, standing);

    /// <summary>What <paramref name="standing" /> allows in each of <paramref name="teamIds" /> of <paramref name="tree" />, by team id.</summary>
    public static Dictionary<long, TeamRights> RightsInEach(this TeamTree tree, IEnumerable<long> teamIds, WorkspaceStanding standing) =>
        teamIds.Distinct().ToDictionary(teamId => teamId, teamId => tree.RightsIn(teamId, standing));
}
