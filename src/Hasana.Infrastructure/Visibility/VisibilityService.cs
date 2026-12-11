using Hasana.Application.Visibility;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class VisibilityService(HasanaDbContext db) : IVisibility
{
    public async Task<ReadScope> GetScopeAsync(long personId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        List<long> teamIds = await db.Teams.Select(team => team.Id).ToListAsync(cancellationToken);
        return new ReadScope(teamIds.Where(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.WorkOnProjects)).ToList());
    }
}
