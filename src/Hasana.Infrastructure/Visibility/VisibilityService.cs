using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Visibility;

internal sealed class VisibilityService(HasanaDbContext db, ICurrentSession session) : IVisibility
{
    public Task<ReadScope> GetScopeAsync(CancellationToken cancellationToken) =>
        GetScopeOfAsync(session.PersonId ?? throw new InvalidOperationException("Reading needs a signed-in person."), cancellationToken);

    public async Task<ReadScope> GetScopeOfAsync(long personId, CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        if (standing.Roles.Count == 0)
            return new ReadScope(personId, new ReadReach(standing.IsWorkspaceAdmin, [], []));

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        List<long> workedTeamIds = new();
        List<long> dispatchedTeamIds = new();
        foreach (long teamId in tree.TeamIds)
        {
            TeamRights rights = tree.RightsIn(teamId, standing);
            if (rights.Has(TeamRight.WorkOnProjects))
                workedTeamIds.Add(teamId);
            if (rights.Has(TeamRight.Dispatch))
                dispatchedTeamIds.Add(teamId);
        }

        return new ReadScope(personId, new ReadReach(standing.IsWorkspaceAdmin, workedTeamIds, dispatchedTeamIds));
    }
}
