using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Portfolios;
using Hasana.Application.Visibility;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioTree(HasanaDbContext db, IVisibility visibility, IWorkingCalendarService calendars, TimeProvider clock) : IPortfolioTree
{
    public async Task<bool> WouldCycleAsync(long portfolioId, long nestedPortfolioId, CancellationToken cancellationToken) =>
        await PathsFrom([nestedPortfolioId]).AnyAsync(path => path.PortfolioId == portfolioId, cancellationToken);

    public IQueryable<Project> ProjectsUnder(long portfolioId) => ListedThrough(PathsFrom([portfolioId]));

    public async Task<IQueryable<Project>> ReadReadableProjectsUnderAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return ListedThrough(PathsFrom([portfolioId]).Where(IsReadable(scope))).Where(scope.Projects);
    }

    public async Task<IReadOnlyList<NestedPortfolioReadout>> ReadNestedAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<PortfolioItem> items = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId);
        List<Portfolio> nested = await db.Portfolios.AsNoTracking().Include(portfolio => portfolio.Team).Where(scope.Portfolios)
            .Where(portfolio => items.Any(item => item.NestedPortfolioId == portfolio.Id)).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, PortfolioRollup> rollups = await ReadRollupsAsync(nested.Select(portfolio => portfolio.Id).ToList(), cancellationToken);
        return nested.Select(portfolio => new NestedPortfolioReadout(portfolio, rollups[portfolio.Id])).ToList();
    }

    public async Task<IReadOnlyDictionary<long, PortfolioRollup>> ReadRollupsAsync(IReadOnlyCollection<long> portfolioIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        IQueryable<NestingPath> readablePaths = PathsFrom(portfolioIds).Where(IsReadable(scope));
        IQueryable<PortfolioItem> listings = db.PortfolioItems;
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<Project> late = db.Projects.Where(Project.LateOn(today));
        IQueryable<StatusUpdate> updates = db.StatusUpdates;
        List<PortfolioRollupCounts> rollups = await readablePaths
            .Join(listings, path => path.PortfolioId, item => item.PortfolioId, (path, item) => new ListedUnder { TopId = path.TopId, ProjectId = item.ProjectId!.Value })
            .Join(readableProjects, listed => listed.ProjectId, project => project.Id, (listed, project) => new ListedUnder
            {
                TopId = listed.TopId,
                ProjectId = project.Id,
                Status = updates.Where(update => update.ProjectId == project.Id).OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
                    .Select(update => (StatusUpdateValue?)update.Value).FirstOrDefault(),
                IsDelivery = project.Kind == ProjectKind.Delivery,
                IsLate = late.Any(other => other.Id == project.Id),
                StartDate = project.StartDate,
                TargetFinish = project.TargetFinish,
            })
            .Distinct()
            .GroupBy(listed => listed.TopId)
            .Select(under => new PortfolioRollupCounts
            {
                PortfolioId = under.Key,
                ProjectCount = under.Count(),
                OnTrackCount = under.Count(listed => listed.Status == StatusUpdateValue.OnTrack),
                AtRiskCount = under.Count(listed => listed.Status == StatusUpdateValue.AtRisk),
                OffTrackCount = under.Count(listed => listed.Status == StatusUpdateValue.OffTrack),
                UnsaidCount = under.Count(listed => listed.IsDelivery && listed.Status == null),
                OnHoldCount = under.Count(listed => listed.Status == StatusUpdateValue.OnHold),
                EndedCount = under.Count(listed => listed.Status == StatusUpdateValue.Complete || listed.Status == StatusUpdateValue.Dropped),
                LateCount = under.Count(listed => listed.IsLate),
                EarliestStart = under.Min(listed => listed.StartDate),
                LatestFinish = under.Max(listed => listed.TargetFinish),
            }).ToListAsync(cancellationToken);
        Dictionary<long, PortfolioRollup> found = rollups.ToDictionary(counts => counts.PortfolioId, PortfolioRollup.From);
        return portfolioIds.ToDictionary(id => id, id => found.GetValueOrDefault(id, PortfolioRollup.None));
    }

    /// <summary>The projects that a portfolio at the end of one of <paramref name="paths" /> lists.</summary>
    private IQueryable<Project> ListedThrough(IQueryable<NestingPath> paths)
    {
        IQueryable<long> reached = paths.Select(path => path.PortfolioId);
        IQueryable<PortfolioItem> listings = db.PortfolioItems.Where(item => reached.Contains(item.PortfolioId));
        return db.Projects.Where(project => listings.Any(item => item.ProjectId == project.Id));
    }

    /// <summary>Whether <paramref name="scope" /> may read every portfolio on a path, so the portfolio it ends at is reached through portfolios the reader may read.</summary>
    private Expression<Func<NestingPath, bool>> IsReadable(ReadScope scope)
    {
        IQueryable<Portfolio> readable = db.Portfolios.Where(scope.Portfolios);
        return path => path.Through.All(id => readable.Any(portfolio => portfolio.Id == id));
    }

    /// <summary>
    ///     A path down from each of <paramref name="portfolioIds" /> to that portfolio itself and to every portfolio below it at any depth, one row for each way
    ///     down.
    /// </summary>
    private IQueryable<NestingPath> PathsFrom(IReadOnlyCollection<long> portfolioIds)
    {
        long[] topIds = portfolioIds.ToArray();
        return db.Database.SqlQuery<NestingPath>($"""
            WITH RECURSIVE below(top_id, portfolio_id, through) AS (
                SELECT id, id, ARRAY[id] FROM portfolios WHERE id = ANY({topIds})
                UNION
                SELECT below.top_id, item.nested_portfolio_id, below.through || item.nested_portfolio_id FROM portfolio_items item JOIN below ON item.portfolio_id = below.portfolio_id
                WHERE item.nested_portfolio_id IS NOT NULL AND item.nested_portfolio_id <> ALL(below.through))
            SELECT top_id, portfolio_id, through FROM below
            """);
    }

    /// <summary>A project listed in a portfolio reached from the one with <c>TopId</c>, with what its rollup counts.</summary>
    private sealed class ListedUnder
    {
        public long TopId { get; init; }

        public long ProjectId { get; init; }

        public StatusUpdateValue? Status { get; init; }

        public bool IsDelivery { get; init; }

        public bool IsLate { get; init; }

        public DateOnly? StartDate { get; init; }

        public DateOnly? TargetFinish { get; init; }
    }

    /// <summary>A way down from <paramref name="TopId" /> to <paramref name="PortfolioId" />, through the portfolios <paramref name="Through" />, both ends included.</summary>
    private sealed record NestingPath(long TopId, long PortfolioId, long[] Through);
}
