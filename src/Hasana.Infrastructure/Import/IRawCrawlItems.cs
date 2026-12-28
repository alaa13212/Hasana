using System.Text.Json.Nodes;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Changes the items of the Raw crawl, inside the transaction that holds the import.</summary>
internal interface IRawCrawlItems
{
    /// <summary>Has the round of <paramref name="found" /> fetch each item it has not come across yet; the caller saves.</summary>
    Task AddAsync(FoundItems found, CancellationToken cancellationToken);

    /// <summary>Records the projects of a list Asana answered, each new one taken by the crawl; the caller saves.</summary>
    Task MergeProjectsAsync(JsonArray projects, CancellationToken cancellationToken);

    /// <summary>Deletes <paramref name="items" /> and queues the deleting of their content, saving both at once.</summary>
    Task RemoveAsync(IQueryable<RawItem> items, CancellationToken cancellationToken);

    /// <summary>As <see cref="RemoveAsync" />, everything, once the crawl takes no project and no project's data is stored.</summary>
    Task RemoveUnusedSharedAsync(CancellationToken cancellationToken);

    /// <summary>The items Asana did not share with the crawl of <paramref name="round" /> or Hasana refused to download, in the workspace and the projects it takes.</summary>
    IQueryable<RawItem> Refused(int round);
}
