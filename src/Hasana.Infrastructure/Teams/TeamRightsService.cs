using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamRightsService(HasanaDbContext db) : ITeamRights
{
    public async Task<TeamRights> GetAsync(long personId, long teamId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        return tree.RightsIn(teamId, await db.ReadStandingAsync(personId, cancellationToken));
    }
}
