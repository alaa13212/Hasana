using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamRightsService(HasanaDbContext db) : ITeamRights
{
    public async Task<TeamRights> GetAsync(long personId, long teamId, CancellationToken cancellationToken) =>
        (await GetEachAsync(personId, [teamId], cancellationToken))[teamId];

    public async Task<IReadOnlyDictionary<long, TeamRights>> GetEachAsync(long personId, IEnumerable<long> teamIds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        return teamIds.Distinct().ToDictionary(teamId => teamId, teamId => tree.RightsIn(teamId, standing));
    }
}
