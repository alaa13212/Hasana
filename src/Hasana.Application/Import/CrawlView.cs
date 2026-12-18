using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     How the crawl stands: the items fetched and waiting, the estimated minutes left while it runs and enough has been fetched to
///     tell, until when it waits, and whether any Raw crawl data is kept.
/// </summary>
public sealed record CrawlView(CrawlState State, int FetchedItems, int WaitingItems, int? MinutesLeft, DateTimeOffset? WaitsUntil, DateTimeOffset? EndedAt, CrawlProblem? Problem, bool HasData)
{
    public static CrawlView From(AsanaImport import, CrawlTally tally) => new(import.State, tally.Fetched, tally.Waiting, import.MinutesLeft(tally.Waiting, tally.Now),
        import.WaitsUntil > tally.Now ? import.WaitsUntil : null, import.EndedAt, import.Problem, tally.HasData);
}
