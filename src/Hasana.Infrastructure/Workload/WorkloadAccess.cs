using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Workload;

internal sealed class WorkloadAccess(HasanaDbContext db, ICurrentSession session) : IWorkloadAccess
{
    public async Task<TeamSubtree> RequireTeamsAsync(long teamId, CancellationToken cancellationToken)
    {
        TeamSubtree shown = await db.ReadTeamSubtreeAsync(teamId, cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        if (!shown.Tree.RightsIn(teamId, standing).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.WorkloadNotAllowed);

        return shown;
    }

    public IQueryable<long> ViewProjectIds(ReadScope scope, long[] teamIds) =>
        db.Projects.Where(scope.Projects).Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);

    public async Task<IReadOnlyDictionary<long, TriageRights>> ReadTriageAsync(TeamSubtree shown, CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        return shown.Teams.ToDictionary(team => team.Id, team =>
        {
            TeamRights rights = shown.Tree.RightsIn(team.Id, standing);
            return new TriageRights(TriageRule.MayTriage(rights), TriageRule.MayClaim(rights, team.IsClaimingAllowed));
        });
    }
}
