using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class PortfolioRows(HasanaDbContext db, IRawCrawl crawl, ILiveReach reach) : IPortfolioRows
{
    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, AsanaPortfolio> known = await db.AsanaPortfolios.ToDictionaryAsync(portfolio => portfolio.Gid, cancellationToken);
        IQueryable<RawItem> lists = db.RawItems.AsNoTracking().Where(item => item.ProjectId == null && item.Kind == RawItemKind.PortfolioItems);
        if (await db.AsanaPortfolioItems.Where(item => lists.Any(list => list.Gid == item.Portfolio.Gid && list.IsStored && !list.IsRefused)).ExecuteDeleteAsync(cancellationToken) > 0)
            reach.Record(db, [LiveItem.ImportMapping]);

        RawPortfolios records = crawl.Portfolios;
        List<AsanaPortfolio> unavailable = new();
        foreach (var list in await lists.Select(item => new { item.Gid, IsRead = item.IsStored && !item.IsRefused }).ToListAsync(cancellationToken))
        {
            JsonObject? record = await records.ReadAsync(list.Gid, cancellationToken);
            if (!known.Remove(list.Gid, out AsanaPortfolio? portfolio))
            {
                if (record is null)
                    continue;

                portfolio = db.AsanaPortfolios.Add(new AsanaPortfolio { Gid = list.Gid }).Entity;
            }

            if (record is not null)
            {
                portfolio.Name = record["name"].AsName(AsanaImport.MAX_NAME_LENGTH) is { Length: > 0 } name ? name : list.Gid;
                portfolio.IsArchived = record["archived"].AsFlag() ?? false;
            }

            portfolio.IsUnavailable = record is null || !list.IsRead;
            if (portfolio.IsUnavailable)
                unavailable.Add(portfolio);

            if (list.IsRead)
            {
                JsonNode? items = await crawl.SharedItems.ReadAsync(RawItemKind.PortfolioItems, list.Gid, cancellationToken);
                portfolio.Items.AddRange(items.RecordsOf().Select(item => item.GidOf()).OfType<string>().Distinct().Select(gid => new AsanaPortfolioItem { Gid = gid }));
            }
        }

        await KeepHeldAsync(unavailable, known, cancellationToken);
        if (!await db.RawItems.AnyAsync(item => item.ProjectId == null && item.Kind == RawItemKind.Portfolios && item.IsRefused, cancellationToken))
        {
            db.AsanaPortfolios.RemoveRange(known.Values);
            return;
        }

        foreach (AsanaPortfolio portfolio in known.Values)
            portfolio.IsUnavailable = true;
    }

    public async Task<IReadOnlyList<PortfolioTeam>> ReadAsync(IQueryable<AsanaPortfolio> portfolios, CancellationToken cancellationToken)
    {
        List<AsanaPortfolio> read = await portfolios.AsNoTracking().ToListAsync(cancellationToken);
        var counts = await db.AsanaPortfolioItems.Where(item => item.Portfolio.TeamId == null && portfolios.Any(portfolio => portfolio.Id == item.PortfolioId))
            .Join(db.ProjectMappings.Crawled().Where(row => row.TeamId != null), item => item.Gid, row => row.Project.Gid, (item, row) => new { item.PortfolioId, TeamId = row.TeamId!.Value })
            .GroupBy(listed => new { listed.PortfolioId, listed.TeamId })
            .Select(group => new { group.Key.PortfolioId, group.Key.TeamId, Count = group.Count() })
            .ToListAsync(cancellationToken);
        ILookup<long, KeyValuePair<long, int>> projectsByTeam = counts.ToLookup(count => count.PortfolioId, count => KeyValuePair.Create(count.TeamId, count.Count));
        return read.Select(portfolio => new PortfolioTeam(portfolio, portfolio.TeamGiven(projectsByTeam[portfolio.Id].ToDictionary()))).ToList();
    }

    public async Task<IReadOnlyList<PortfolioTeam>> ChooseAsync(ImportLoadForm form, CancellationToken cancellationToken)
    {
        if (form.Kind == ImportLoadKind.Project)
            return [];

        IQueryable<AsanaPortfolio> chosen = form.Kind == ImportLoadKind.Bulk ? db.AsanaPortfolios : Holding(form.ProjectIds);
        IQueryable<AsanaPortfolio> brought = chosen.Where(portfolio => !portfolio.IsArchived && !portfolio.IsUnavailable);
        ILookup<long, string> nested = (await db.AsanaPortfolioItems.AsNoTracking()
                .Where(item => brought.Any(portfolio => portfolio.Id == item.PortfolioId) && chosen.Any(portfolio => portfolio.Gid == item.Gid)).ToListAsync(cancellationToken))
            .ToLookup(item => item.PortfolioId, item => item.Gid);
        List<PortfolioTeam> named = (await ReadAsync(chosen, cancellationToken)).OrderBy(row => row.Portfolio.Name, StringComparer.Ordinal).ThenBy(row => row.Portfolio.Id).ToList();
        HashSet<string> listed = nested.SelectMany(gids => gids).ToHashSet();
        return [.. InnermostFirst(named.Where(row => !row.Portfolio.IsLeftOut).ToList(), nested), .. named.Where(row => row.Portfolio.IsLeftOut && !listed.Contains(row.Portfolio.Gid))];
    }

    /// <summary><paramref name="portfolios" /> with each after those of them it lists, as <paramref name="nested" /> gives their Asana ids by its id; portfolios holding each other come in either order.</summary>
    private static List<PortfolioTeam> InnermostFirst(List<PortfolioTeam> portfolios, ILookup<long, string> nested)
    {
        Dictionary<string, PortfolioTeam> byGid = portfolios.ToDictionary(row => row.Portfolio.Gid);
        HashSet<string> visited = new();
        List<PortfolioTeam> ordered = new();
        foreach (PortfolioTeam row in portfolios)
            Visit(row);

        return ordered;

        void Visit(PortfolioTeam row)
        {
            if (!visited.Add(row.Portfolio.Gid))
                return;

            foreach (string gid in nested[row.Portfolio.Id].Where(byGid.ContainsKey))
                Visit(byGid[gid]);

            ordered.Add(row);
        }
    }

    /// <summary>The portfolios that hold one of the crawled projects with the ids <paramref name="projectIds" />, directly or in a portfolio inside them that is not left out.</summary>
    private IQueryable<AsanaPortfolio> Holding(List<long> projectIds) => db.AsanaPortfolios.FromSql($"""
        WITH RECURSIVE holding(id) AS (
            SELECT item.portfolio_id
            FROM asana_portfolio_items item
            JOIN asana_projects project ON project.gid = item.gid
            WHERE project.id = ANY({projectIds})
            UNION
            SELECT item.portfolio_id
            FROM holding
            JOIN asana_portfolios held ON held.id = holding.id AND NOT held.is_archived AND NOT held.is_unavailable
            JOIN asana_portfolio_items item ON item.gid = held.gid
        )
        SELECT portfolio.* FROM asana_portfolios portfolio WHERE portfolio.id IN (SELECT id FROM holding)
        """);

    /// <summary>Takes from <paramref name="gone" />, whose Asana ids are its keys, and marks unavailable each portfolio that one of <paramref name="unavailable" /> listed before, directly or in a portfolio inside it.</summary>
    private async Task KeepHeldAsync(List<AsanaPortfolio> unavailable, Dictionary<string, AsanaPortfolio> gone, CancellationToken cancellationToken)
    {
        while (unavailable.Count > 0 && gone.Count > 0)
        {
            long[] holders = unavailable.Select(portfolio => portfolio.Id).ToArray();
            string[] missing = gone.Keys.ToArray();
            List<string> held = await db.AsanaPortfolioItems.Where(item => holders.Contains(item.PortfolioId) && missing.Contains(item.Gid)).Select(item => item.Gid).Distinct().ToListAsync(cancellationToken);
            unavailable = held.Select(gid => gone[gid]).ToList();
            foreach (AsanaPortfolio portfolio in unavailable)
            {
                portfolio.IsUnavailable = true;
                gone.Remove(portfolio.Gid);
            }
        }
    }
}
