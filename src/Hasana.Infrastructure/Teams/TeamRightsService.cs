using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamRightsService(HasanaDbContext db, ISharedReads reads) : ITeamRights
{
    public async Task<TeamRights> GetAsync(long personId, long teamId, CancellationToken cancellationToken) =>
        (await GetEachAsync(personId, [teamId], cancellationToken))[teamId];

    public async Task<IReadOnlyDictionary<long, TeamRights>> GetEachAsync(long personId, IEnumerable<long> teamIds, CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await reads.ReadStandingAsync(db, personId, cancellationToken);
        return (await reads.ReadTeamTreeAsync(db, cancellationToken)).RightsInEach(teamIds, standing);
    }
}
