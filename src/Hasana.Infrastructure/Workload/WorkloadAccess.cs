using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Application.Workload;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Portfolios;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Workload;

internal sealed class WorkloadAccess(HasanaDbContext db, ICurrentSession session, IVisibility visibility, IPortfolioAccess portfolios, IPortfolioTree tree) : IWorkloadAccess
{
    public Task<WorkloadOpening> RequireOpenAsync(WorkloadScope scope, CancellationToken cancellationToken) => scope.Kind switch
    {
        WorkloadScopeKind.Team => RequireTeamAsync(scope, cancellationToken),
        WorkloadScopeKind.Portfolio => RequirePortfolioAsync(scope, cancellationToken),
        _ => throw new RefusedException(Refusal.UnknownTeam),
    };

    public IQueryable<TaskItem> HeldTasks(WorkloadOpening opening)
    {
        IQueryable<long> viewed = opening.ViewedProjectIds;
        IQueryable<TaskListing> listings = db.TaskListings();
        return db.Tasks.AsNoTracking().Where(task => task.ClosedAt == null && task.DueDate != null && task.AssigneeId != null && task.AssigneeTeamId != null
                                                     && task.Assignee!.DeactivatedAt == null
                                                     && listings.Any(listing => listing.TaskId == task.Id && viewed.Contains(listing.ProjectId)));
    }

    public async Task<long[]> ReadGroupTeamIdsAsync(WorkloadOpening opening, CancellationToken cancellationToken) =>
        opening.Teams is { } shown ? shown.Ids : await HeldTasks(opening).Select(task => task.AssigneeTeamId!.Value).Distinct().ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, TriageRights>> ReadTriageAsync(TeamSubtree shown, CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        return shown.Teams.ToDictionary(team => team.Id, team =>
        {
            TeamRights rights = shown.Tree.RightsIn(team.Id, standing);
            return new TriageRights(TriageRule.MayTriage(rights), TriageRule.MayClaim(rights, team.IsClaimingAllowed));
        });
    }

    /// <summary>The team's Workload, when the caller may open it.</summary>
    private async Task<WorkloadOpening> RequireTeamAsync(WorkloadScope scope, CancellationToken cancellationToken)
    {
        TeamSubtree shown = await db.ReadTeamSubtreeAsync(scope.Id, cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        if (!shown.Tree.RightsIn(scope.Id, standing).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.WorkloadNotAllowed);

        ReadScope reader = await visibility.GetScopeAsync(cancellationToken);
        long[] teamIds = shown.Ids;
        IQueryable<long> viewed = db.Projects.Where(reader.Projects).Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);
        return new WorkloadOpening(scope, shown.Top.Name, viewed, shown);
    }

    /// <summary>The portfolio's Workload, when the caller may read the portfolio.</summary>
    private async Task<WorkloadOpening> RequirePortfolioAsync(WorkloadScope scope, CancellationToken cancellationToken)
    {
        Portfolio portfolio = await portfolios.RequireReadAsync(scope.Id, cancellationToken);
        IQueryable<Project> under = await tree.ReadReadableProjectsUnderAsync(scope.Id, cancellationToken);
        return new WorkloadOpening(scope, portfolio.Name, under.Select(project => project.Id), null);
    }
}
