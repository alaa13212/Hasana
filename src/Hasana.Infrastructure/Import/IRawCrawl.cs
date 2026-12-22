using System.Text.Json.Nodes;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Reads what the Raw crawl stored.</summary>
internal interface IRawCrawl
{
    /// <summary>The stored items that every project shares, among them the portfolios'.</summary>
    RawProjectItems SharedItems { get; }

    /// <summary>The stored items of the crawled project with the id <paramref name="projectId" />.</summary>
    RawProjectItems ItemsOf(long projectId);

    /// <summary>The records of <paramref name="kind" /> that every project shares, by their Asana ids; none when the crawl stored none.</summary>
    Task<IReadOnlyDictionary<string, JsonObject>> ReadDefinitionsAsync(RawItemKind kind, CancellationToken cancellationToken);
}
