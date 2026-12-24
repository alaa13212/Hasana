using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioAccess(HasanaDbContext db, IVisibility visibility, IProjectAccess projects, IDeletionRights deletionRights) : IPortfolioAccess
{
    public async Task<Portfolio> RequireReadAsync(long portfolioId, CancellationToken cancellationToken) =>
        await FindReadableAsync(db.Portfolios.AsNoTracking(), portfolioId, cancellationToken);

    public async Task<Portfolio> RequireChangeAsync(long portfolioId, CancellationToken cancellationToken)
    {
        Portfolio portfolio = await FindReadableAsync(db.Portfolios, portfolioId, cancellationToken);
        if (!await CanChangeAsync(portfolio.TeamId, cancellationToken))
            throw new RefusedException(Refusal.PortfolioChangeNotAllowed);

        return portfolio;
    }

    public Task ChangeAsync(long portfolioId, Func<Portfolio, Task> change, CancellationToken cancellationToken) =>
        db.ChangeHoldingPortfolioAsync(portfolioId, async () =>
        {
            await change(await RequireChangeAsync(portfolioId, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });

    public async Task RequireCreateAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        if (!await projects.CanLeadAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.PortfolioCreationNotAllowed);
    }

    public Task<bool> CanChangeAsync(long teamId, CancellationToken cancellationToken) => projects.CanWorkAsync(teamId, cancellationToken);

    public Task<IReadOnlySet<long>> ChangeableAmongAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken) => projects.WorkedAmongAsync(teamIds, cancellationToken);

    public Task<bool> CanDeleteAsync(long teamId, CancellationToken cancellationToken) => deletionRights.MayDeleteOwnedByAsync(teamId, cancellationToken);

    public async Task<IReadOnlyList<PortfolioSummary>> ReadListingAsync(long projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Portfolio> listing = await db.Portfolios.AsNoTracking().Include(portfolio => portfolio.Team).Where(scope.Portfolios)
            .Where(portfolio => portfolio.Items.Any(item => item.ProjectId == projectId))
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        return listing.Select(portfolio => PortfolioSummary.From(portfolio)).ToList();
    }

    public IQueryable<PortfolioItem> HiddenItemsOf(long portfolioId, ReadScope scope)
    {
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<Portfolio> readablePortfolios = db.Portfolios.Where(scope.Portfolios);
        return db.PortfolioItems.Where(item => item.PortfolioId == portfolioId && (item.ProjectId != null
            ? !readableProjects.Any(project => project.Id == item.ProjectId)
            : !readablePortfolios.Any(nestedPortfolio => nestedPortfolio.Id == item.NestedPortfolioId)));
    }

    private async Task<Portfolio> FindReadableAsync(IQueryable<Portfolio> portfolios, long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await portfolios.Include(portfolio => portfolio.Team).Where(scope.Portfolios).SingleOrDefaultAsync(portfolio => portfolio.Id == portfolioId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownPortfolio);
    }
}
