using System.Text.Json.Nodes;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Reads what the Raw crawl stored.</summary>
internal interface IRawCrawl
{
    /// <summary>The stored items that every project shares, among them the portfolios' and goals'.</summary>
    StoredRawItems SharedItems { get; }

    /// <summary>The stored records of the portfolios, the list of them read at most once.</summary>
    RawPortfolios Portfolios { get; }

    /// <summary>The stored items of the crawled project with the id <paramref name="projectId" />.</summary>
    StoredRawItems ItemsOf(long projectId);

    /// <summary>The records of <paramref name="kind" /> that every project shares, by their Asana ids; none when the crawl stored none.</summary>
    Task<IReadOnlyDictionary<string, JsonObject>> ReadDefinitionsAsync(RawItemKind kind, CancellationToken cancellationToken);

    /// <summary>The one of those records with the Asana id <paramref name="gid" />, the others not kept in memory; null when the crawl stored none.</summary>
    Task<JsonObject?> FindDefinitionAsync(RawItemKind kind, string gid, CancellationToken cancellationToken);
}
