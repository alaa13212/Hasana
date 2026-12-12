using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class VisibilityService(HasanaDbContext db, ICurrentSession session) : IVisibility
{
    public async Task<ReadScope> GetScopeAsync(CancellationToken cancellationToken)
    {
        long personId = session.PersonId ?? throw new InvalidOperationException("Reading needs a signed-in person.");
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        List<long> teamIds = await db.Teams.Select(team => team.Id).ToListAsync(cancellationToken);
        List<long> workedTeamIds = teamIds.Where(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.WorkOnProjects)).ToList();
        List<long> dispatchedTeamIds = teamIds.Where(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch)).ToList();
        return new ReadScope(personId, new ReadReach(standing.IsWorkspaceAdmin, workedTeamIds, dispatchedTeamIds));
    }
}
