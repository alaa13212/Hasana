using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class VisibilityService(HasanaDbContext db, IChangeActor actor) : IVisibility
{
    public async Task<ReadScope> GetScopeAsync(CancellationToken cancellationToken) =>
        await ScopeOfAsync(actor.PersonId ?? ReadScope.NOBODY_ID, await actor.ReadStandingAsync(cancellationToken), cancellationToken);

    public async Task<ReadScope> GetScopeOfAsync(long personId, CancellationToken cancellationToken) =>
        await ScopeOfAsync(personId, await db.ReadStandingAsync(personId, cancellationToken), cancellationToken);

    public async Task<IReadOnlySet<AccessItem>> ReadableAmongAsync(ReadScope scope, IReadOnlyCollection<AccessItem> items, CancellationToken cancellationToken)
    {
        long[] projectIds = items.Select(item => item.ProjectId).OfType<long>().Distinct().ToArray();
        long[] portfolioIds = items.Select(item => item.PortfolioId).OfType<long>().Distinct().ToArray();
        List<long> projects = projectIds.Length == 0
            ? []
            : await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken);
        List<long> portfolios = portfolioIds.Length == 0
            ? []
            : await db.Portfolios.Where(scope.Portfolios).Where(portfolio => portfolioIds.Contains(portfolio.Id)).Select(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        return new HashSet<AccessItem>([.. projects.Select(AccessItem.OfProject), .. portfolios.Select(AccessItem.OfPortfolio)]);
    }

    /// <summary>What a person with <paramref name="personId" />, or an Actor that is no person, may read with <paramref name="standing" />.</summary>
    private async Task<ReadScope> ScopeOfAsync(long personId, WorkspaceStanding standing, CancellationToken cancellationToken)
    {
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
