using Hasana.Application.Portfolios;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioTree(HasanaDbContext db, IVisibility visibility) : IPortfolioTree
{
    public async Task<bool> WouldCircleAsync(long portfolioId, long nestedPortfolioId, CancellationToken cancellationToken)
    {
        if (portfolioId == nestedPortfolioId)
            return true;

        await db.HoldPortfolioNestingAsync(cancellationToken);
        return await db.Database.SqlQuery<bool>($"""
            WITH RECURSIVE below(id) AS (
                SELECT nested_portfolio_id FROM portfolio_items WHERE portfolio_id = {nestedPortfolioId} AND nested_portfolio_id IS NOT NULL
                UNION
                SELECT item.nested_portfolio_id FROM portfolio_items item JOIN below ON item.portfolio_id = below.id WHERE item.nested_portfolio_id IS NOT NULL)
            SELECT EXISTS (SELECT 1 FROM below WHERE id = {portfolioId}) AS "Value"
            """).SingleAsync(cancellationToken);
    }

    public async Task<IQueryable<Project>> ReadReadableProjectsUnderAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] portfolioIds = (await ReadReadableNestingAsync(portfolioId, scope, cancellationToken)).SelfAndBelow(portfolioId).ToArray();
        return db.Projects.Where(scope.Projects).Where(project => db.PortfolioItems.Any(item => item.ProjectId == project.Id && portfolioIds.Contains(item.PortfolioId)));
    }

    public async Task<PortfolioRollup> RollUpAsync(long portfolioId, CancellationToken cancellationToken)
    {
        IQueryable<Project> under = await ReadReadableProjectsUnderAsync(portfolioId, cancellationToken);
        List<RolledUpProject> projects = await under.AsNoTracking().Select(project => new RolledUpProject(
            db.StatusUpdates.Where(update => update.ProjectId == project.Id).OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
                .Select(update => (StatusUpdateValue?)update.Value).FirstOrDefault(), project.TargetFinish)).ToListAsync(cancellationToken);
        return PortfolioRollup.Of(projects);
    }

    /// <summary>The nesting below the portfolio with <paramref name="portfolioId" /> through the portfolios <paramref name="scope" /> may read.</summary>
    private async Task<ReadableNesting> ReadReadableNestingAsync(long portfolioId, ReadScope scope, CancellationToken cancellationToken)
    {
        List<NestingLink> links = await db.Database.SqlQuery<NestingLink>($"""
            WITH RECURSIVE below(portfolio_id, nested_portfolio_id) AS (
                SELECT portfolio_id, nested_portfolio_id FROM portfolio_items WHERE portfolio_id = {portfolioId} AND nested_portfolio_id IS NOT NULL
                UNION
                SELECT item.portfolio_id, item.nested_portfolio_id FROM portfolio_items item JOIN below ON item.portfolio_id = below.nested_portfolio_id
                WHERE item.nested_portfolio_id IS NOT NULL)
            SELECT portfolio_id, nested_portfolio_id FROM below
            """).ToListAsync(cancellationToken);
        long[] nestedIds = links.Select(link => link.NestedPortfolioId).Distinct().ToArray();
        HashSet<long> readable = (await db.Portfolios.Where(scope.Portfolios).Where(portfolio => nestedIds.Contains(portfolio.Id)).Select(portfolio => portfolio.Id)
            .ToListAsync(cancellationToken)).ToHashSet();
        return new ReadableNesting(links.Where(link => readable.Contains(link.NestedPortfolioId)).ToLookup(link => link.PortfolioId, link => link.NestedPortfolioId));
    }

    /// <summary>One portfolio listed in another.</summary>
    private sealed record NestingLink(long PortfolioId, long NestedPortfolioId);

    /// <summary>The portfolios each portfolio lists that a reader may read.</summary>
    private sealed class ReadableNesting(ILookup<long, long> children)
    {
        /// <summary>The portfolio with <paramref name="portfolioId" /> and the readable portfolios below it at any depth.</summary>
        public HashSet<long> SelfAndBelow(long portfolioId)
        {
            HashSet<long> reached = [portfolioId];
            Queue<long> waiting = new([portfolioId]);
            while (waiting.TryDequeue(out long next))
            {
                foreach (long child in children[next].Where(reached.Add))
                    waiting.Enqueue(child);
            }

            return reached;
        }
    }
}
