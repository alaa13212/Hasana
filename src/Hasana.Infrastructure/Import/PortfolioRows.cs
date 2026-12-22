using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class PortfolioRows(HasanaDbContext db, IRawCrawl crawl) : IPortfolioRows
{
    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, AsanaPortfolio> known = await db.AsanaPortfolios.ToDictionaryAsync(portfolio => portfolio.Gid, cancellationToken);
        await db.AsanaPortfolioItems.ExecuteDeleteAsync(cancellationToken);
        foreach ((string gid, JsonObject record) in await ReadRecordsAsync(cancellationToken))
        {
            if (!known.Remove(gid, out AsanaPortfolio? portfolio))
                portfolio = db.AsanaPortfolios.Add(new AsanaPortfolio { Gid = gid }).Entity;

            portfolio.Name = record["name"].AsName(AsanaImport.MAX_NAME_LENGTH) is { Length: > 0 } name ? name : gid;
            portfolio.IsArchived = record["archived"].AsFlag() ?? false;
            JsonNode? items = await crawl.SharedItems.ReadAsync(RawItemKind.PortfolioItems, gid, cancellationToken);
            portfolio.Items.AddRange(items.RecordsOf().Select(item => item.GidOf()).OfType<string>().Distinct().Select(itemGid => new AsanaPortfolioItem { Gid = itemGid }));
        }

        db.AsanaPortfolios.RemoveRange(known.Values);
    }

    public async Task<IReadOnlyDictionary<long, long?>> ReadTeamsAsync(IReadOnlyCollection<AsanaPortfolio> portfolios, CancellationToken cancellationToken)
    {
        long[] undecided = portfolios.Where(portfolio => portfolio.TeamId is null).Select(portfolio => portfolio.Id).ToArray();
        var counts = await db.AsanaPortfolioItems.Where(item => undecided.Contains(item.PortfolioId))
            .Join(db.ProjectMappings.Crawled().Where(row => row.TeamId != null), item => item.Gid, row => row.Project.Gid, (item, row) => new { item.PortfolioId, TeamId = row.TeamId!.Value })
            .GroupBy(listed => new { listed.PortfolioId, listed.TeamId })
            .Select(group => new { group.Key.PortfolioId, group.Key.TeamId, Count = group.Count() })
            .ToListAsync(cancellationToken);
        ILookup<long, KeyValuePair<long, int>> projectsByTeam = counts.ToLookup(count => count.PortfolioId, count => KeyValuePair.Create(count.TeamId, count.Count));
        return portfolios.ToDictionary(portfolio => portfolio.Id, portfolio => portfolio.TeamGiven(projectsByTeam[portfolio.Id].ToDictionary()));
    }

    public async Task<IReadOnlyList<AsanaPortfolio>> ChooseAsync(ImportLoadForm form, CancellationToken cancellationToken)
    {
        List<AsanaPortfolio> chosen = form.Kind switch
        {
            ImportLoadKind.Bulk => await db.AsanaPortfolios.AsNoTracking().ToListAsync(cancellationToken),
            ImportLoadKind.Trial => await ReadHoldingAsync(form.ProjectIds, cancellationToken),
            _ => [],
        };
        long[] ids = chosen.Select(portfolio => portfolio.Id).ToArray();
        string[] gids = chosen.Select(portfolio => portfolio.Gid).ToArray();
        ILookup<long, string> nested = (await db.AsanaPortfolioItems.AsNoTracking().Where(item => ids.Contains(item.PortfolioId) && gids.Contains(item.Gid)).ToListAsync(cancellationToken))
            .ToLookup(item => item.PortfolioId, item => item.Gid);
        List<AsanaPortfolio> named = chosen.OrderBy(portfolio => portfolio.Name, StringComparer.Ordinal).ThenBy(portfolio => portfolio.Id).ToList();
        List<AsanaPortfolio> brought = InnermostFirst(named.Where(portfolio => !portfolio.IsArchived).ToList(), nested);
        HashSet<string> listed = brought.SelectMany(portfolio => nested[portfolio.Id]).ToHashSet();
        return [.. brought, .. named.Where(portfolio => portfolio.IsArchived && !listed.Contains(portfolio.Gid))];
    }

    /// <summary><paramref name="portfolios" /> with each after those of them it lists, as <paramref name="nested" /> gives their Asana ids by its id; portfolios holding each other come in either order.</summary>
    private static List<AsanaPortfolio> InnermostFirst(List<AsanaPortfolio> portfolios, ILookup<long, string> nested)
    {
        Dictionary<string, AsanaPortfolio> byGid = portfolios.ToDictionary(portfolio => portfolio.Gid);
        HashSet<string> visited = new();
        List<AsanaPortfolio> ordered = new();
        foreach (AsanaPortfolio portfolio in portfolios)
            Visit(portfolio);

        return ordered;

        void Visit(AsanaPortfolio portfolio)
        {
            if (!visited.Add(portfolio.Gid))
                return;

            foreach (string gid in nested[portfolio.Id].Where(byGid.ContainsKey))
                Visit(byGid[gid]);

            ordered.Add(portfolio);
        }
    }

    /// <summary>The portfolios that hold one of the crawled projects with the ids <paramref name="projectIds" />, directly or in a portfolio inside them that is not archived.</summary>
    private async Task<List<AsanaPortfolio>> ReadHoldingAsync(List<long> projectIds, CancellationToken cancellationToken)
    {
        Dictionary<long, AsanaPortfolio> holding = new();
        List<string> held = await db.AsanaProjects.Where(project => projectIds.Contains(project.Id)).Select(project => project.Gid).ToListAsync(cancellationToken);
        while (held.Count > 0)
        {
            List<AsanaPortfolio> above = await db.AsanaPortfolios.AsNoTracking().Where(portfolio => portfolio.Items.Any(item => held.Contains(item.Gid))).ToListAsync(cancellationToken);
            held = above.Where(portfolio => holding.TryAdd(portfolio.Id, portfolio) && !portfolio.IsArchived).Select(portfolio => portfolio.Gid).ToList();
        }

        return holding.Values.ToList();
    }

    /// <summary>Asana's records of the portfolios the crawl read whole, by their Asana ids: those Asana lists and those another one holds.</summary>
    private async Task<Dictionary<string, JsonObject>> ReadRecordsAsync(CancellationToken cancellationToken)
    {
        var shared = await db.RawItems.AsNoTracking()
            .Where(item => item.ProjectId == null && item.IsStored && !item.IsRefused && (item.Kind == RawItemKind.Portfolio || item.Kind == RawItemKind.PortfolioItems))
            .Select(item => new { item.Kind, item.Gid }).ToListAsync(cancellationToken);
        Dictionary<string, JsonObject> records = (await crawl.ReadDefinitionsAsync(RawItemKind.Portfolios, cancellationToken)).ToDictionary();
        foreach (string gid in shared.Where(item => item.Kind == RawItemKind.Portfolio && !records.ContainsKey(item.Gid)).Select(item => item.Gid))
        {
            if (await crawl.SharedItems.ReadAsync(RawItemKind.Portfolio, gid, cancellationToken) is JsonObject record)
                records[gid] = record;
        }

        HashSet<string> readable = shared.Where(item => item.Kind == RawItemKind.PortfolioItems).Select(item => item.Gid).ToHashSet();
        return records.Where(record => readable.Contains(record.Key)).ToDictionary();
    }
}
