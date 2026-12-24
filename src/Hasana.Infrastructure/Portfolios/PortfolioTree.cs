using System.Linq.Expressions;
using Hasana.Application.Portfolios;
using Hasana.Application.Visibility;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioTree(HasanaDbContext db, IVisibility visibility) : IPortfolioTree
{
    public async Task<bool> WouldCycleAsync(long portfolioId, long nestedPortfolioId, CancellationToken cancellationToken) =>
        portfolioId == nestedPortfolioId || await PathsBelow(nestedPortfolioId).AnyAsync(path => path.PortfolioId == portfolioId, cancellationToken);

    public IQueryable<Project> ProjectsUnder(long portfolioId) => ListedThrough(portfolioId, PathsBelow(portfolioId));

    public async Task<IQueryable<Project>> ReadReadableProjectsUnderAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return ListedThrough(portfolioId, PathsBelow(portfolioId).Where(IsReadable(scope))).Where(scope.Projects);
    }

    public async Task<IReadOnlyList<NestedPortfolioReadout>> ReadNestedAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<PortfolioItem> items = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId);
        IQueryable<NestingPath> readablePaths = PathsBelow(portfolioId).Where(IsReadable(scope));
        IQueryable<PortfolioItem> listings = db.PortfolioItems;
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<StatusUpdate> updates = db.StatusUpdates;
        IQueryable<TopRollup> rollups = readablePaths
            .Join(listings, path => path.PortfolioId, item => item.PortfolioId, (path, item) => new ListedUnder { TopId = path.TopId, ProjectId = item.ProjectId!.Value })
            .Join(readableProjects, listed => listed.ProjectId, project => project.Id, (listed, project) => new ListedUnder
            {
                TopId = listed.TopId,
                ProjectId = project.Id,
                Status = updates.Where(update => update.ProjectId == project.Id).OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
                    .Select(update => (StatusUpdateValue?)update.Value).FirstOrDefault(),
                TargetFinish = project.TargetFinish,
            })
            .Distinct()
            .GroupBy(listed => listed.TopId)
            .Select(under => new TopRollup
            {
                TopId = under.Key,
                OnTrackCount = under.Count(listed => listed.Status == StatusUpdateValue.OnTrack),
                AtRiskCount = under.Count(listed => listed.Status == StatusUpdateValue.AtRisk),
                OffTrackCount = under.Count(listed => listed.Status == StatusUpdateValue.OffTrack),
                LatestFinish = under.Max(listed => listed.TargetFinish),
            });
        return await db.Portfolios.AsNoTracking().Include(nested => nested.Team).Where(scope.Portfolios).Where(nested => items.Any(item => item.NestedPortfolioId == nested.Id))
            .GroupJoin(rollups, nested => nested.Id, rollup => rollup.TopId, (nested, found) => new { nested, found })
            .SelectMany(joined => joined.found.DefaultIfEmpty(), (joined, rollup) => new NestedRollup { Portfolio = joined.nested, Rollup = rollup })
            .OrderBy(row => items.Where(item => item.NestedPortfolioId == row.Portfolio.Id).Select(item => item.Id).First())
            .Select(row => new NestedPortfolioReadout(row.Portfolio, row.Rollup == null
                ? new PortfolioRollup(0, 0, 0, null)
                : new PortfolioRollup(row.Rollup.OnTrackCount, row.Rollup.AtRiskCount, row.Rollup.OffTrackCount, row.Rollup.LatestFinish)))
            .ToListAsync(cancellationToken);
    }

    /// <summary>The projects that the portfolio with <paramref name="portfolioId" /> or one at the end of <paramref name="paths" /> lists.</summary>
    private IQueryable<Project> ListedThrough(long portfolioId, IQueryable<NestingPath> paths)
    {
        IQueryable<long> reached = paths.Select(path => path.PortfolioId);
        IQueryable<PortfolioItem> listings = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId || reached.Contains(item.PortfolioId));
        return db.Projects.Where(project => listings.Any(item => item.ProjectId == project.Id));
    }

    /// <summary>Whether <paramref name="scope" /> may read every portfolio on a path, so the portfolio it ends at is reached through portfolios the reader may read.</summary>
    private Expression<Func<NestingPath, bool>> IsReadable(ReadScope scope)
    {
        IQueryable<Portfolio> readable = db.Portfolios.Where(scope.Portfolios);
        return path => path.Through.All(id => readable.Any(portfolio => portfolio.Id == id));
    }

    /// <summary>
    ///     A path down from each portfolio the one with <paramref name="portfolioId" /> lists to that portfolio and to every portfolio below it at any depth, one
    ///     row for each way down.
    /// </summary>
    private IQueryable<NestingPath> PathsBelow(long portfolioId) =>
        db.Database.SqlQuery<NestingPath>($"""
            WITH RECURSIVE below(top_id, portfolio_id, through) AS (
                SELECT nested_portfolio_id, nested_portfolio_id, ARRAY[nested_portfolio_id] FROM portfolio_items
                WHERE portfolio_id = {portfolioId} AND nested_portfolio_id IS NOT NULL
                UNION
                SELECT below.top_id, item.nested_portfolio_id, below.through || item.nested_portfolio_id FROM portfolio_items item JOIN below ON item.portfolio_id = below.portfolio_id
                WHERE item.nested_portfolio_id IS NOT NULL AND item.nested_portfolio_id <> ALL(below.through))
            SELECT top_id, portfolio_id, through FROM below
            """);

    /// <summary>A project listed in a portfolio reached below a portfolio another lists, with what its rollup counts.</summary>
    private sealed class ListedUnder
    {
        public long TopId { get; init; }

        public long ProjectId { get; init; }

        public StatusUpdateValue? Status { get; init; }

        public DateOnly? TargetFinish { get; init; }
    }

    /// <summary>A nested portfolio with its rollup, missing when no project the reader may read is under it.</summary>
    private sealed class NestedRollup
    {
        public required Portfolio Portfolio { get; init; }

        public TopRollup? Rollup { get; init; }
    }

    /// <summary>A way down from <paramref name="TopId" />, a portfolio another lists, to <paramref name="PortfolioId" />, through the portfolios <paramref name="Through" />, both ends included.</summary>
    private sealed record NestingPath(long TopId, long PortfolioId, long[] Through);

    /// <summary>The counts of a rollup of the portfolio with <c>TopId</c>, which another lists.</summary>
    private sealed class TopRollup
    {
        public long TopId { get; init; }

        public int OnTrackCount { get; init; }

        public int AtRiskCount { get; init; }

        public int OffTrackCount { get; init; }

        public DateOnly? LatestFinish { get; init; }
    }
}
