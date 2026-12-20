using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Application.Workload;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Portfolios;

namespace Hasana.Infrastructure.Workload;

internal sealed class WorkloadAccess(HasanaDbContext db, ICurrentSession session, IVisibility visibility, IPortfolioAccess portfolios, IPortfolioTree tree) : IWorkloadAccess
{
    public async Task<WorkloadOpeningBase> RequireOpenAsync(WorkloadScope scope, CancellationToken cancellationToken) => scope.Kind switch
    {
        WorkloadScopeKind.Team => await RequireTeamAsync(scope, cancellationToken),
        WorkloadScopeKind.Portfolio => await RequirePortfolioAsync(scope, cancellationToken),
        _ => throw new RefusedException(Refusal.UnknownWorkloadScope),
    };

    /// <summary>The team's Workload, when the caller may open it.</summary>
    private async Task<WorkloadOpeningBase> RequireTeamAsync(WorkloadScope scope, CancellationToken cancellationToken)
    {
        TeamSubtree shown = await db.ReadTeamSubtreeAsync(scope.Id, cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        if (!shown.Tree.RightsIn(scope.Id, standing).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.WorkloadNotAllowed);

        ReadScope reader = await visibility.GetScopeAsync(cancellationToken);
        long[] teamIds = shown.Ids;
        IQueryable<long> viewed = db.Projects.Where(reader.Projects).Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);
        return new TeamWorkloadOpening(db, scope, viewed, shown, standing);
    }

    /// <summary>The portfolio's Workload, when the caller may read the portfolio.</summary>
    private async Task<WorkloadOpeningBase> RequirePortfolioAsync(WorkloadScope scope, CancellationToken cancellationToken)
    {
        Portfolio portfolio = await portfolios.RequireReadAsync(scope.Id, cancellationToken);
        IQueryable<Project> under = await tree.ReadReadableProjectsUnderAsync(scope.Id, cancellationToken);
        return new PortfolioWorkloadOpening(db, scope, portfolio.Name, under.Select(project => project.Id));
    }
}
