using System.Text.Json.Nodes;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Changes the items of the Raw crawl; none of these save.</summary>
internal interface IRawCrawlItems
{
    /// <summary>Has the round of <paramref name="found" /> fetch each item it has not come across yet.</summary>
    Task AddAsync(FoundItems found, CancellationToken cancellationToken);

    /// <summary>Records the projects of a list Asana answered, each new one taken by the crawl.</summary>
    Task MergeProjectsAsync(JsonArray projects, CancellationToken cancellationToken);

    /// <summary>Removes <paramref name="items" /> and queues the deleting of their content.</summary>
    Task RemoveAsync(IQueryable<RawItem> items, CancellationToken cancellationToken);
}
