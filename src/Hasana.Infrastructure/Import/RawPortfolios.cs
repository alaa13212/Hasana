using System.Text.Json.Nodes;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

/// <summary>Asana's records of the portfolios that the latest crawl read.</summary>
internal sealed class RawPortfolios(HasanaDbContext db, IRawCrawl crawl)
{
    private IReadOnlyDictionary<string, JsonObject>? _listed;

    /// <summary>The record Asana gave of the portfolio <paramref name="gid" /> itself, else the one in its list of portfolios; null when it gave neither.</summary>
    public async Task<JsonObject?> ReadAsync(string gid, CancellationToken cancellationToken)
    {
        bool hasOwn = await db.RawItems.AnyAsync(item => item.ProjectId == null && item.Kind == RawItemKind.Portfolio && item.Gid == gid && item.IsStored && !item.IsRefused, cancellationToken);
        if (hasOwn && await crawl.SharedItems.ReadAsync(RawItemKind.Portfolio, gid, cancellationToken) is JsonObject own)
            return own;

        _listed ??= await crawl.ReadDefinitionsAsync(RawItemKind.Portfolios, cancellationToken);
        return _listed.GetValueOrDefault(gid);
    }
}
