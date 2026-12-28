using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     How the crawl stands: the items fetched and waiting, the estimated minutes left while it runs and enough has been fetched to
///     tell, until when it waits, and whether any Raw crawl data is kept.
/// </summary>
public sealed record CrawlView(CrawlState State, int FetchedItems, int WaitingItems, int? MinutesLeft, DateTimeOffset? WaitsUntil, DateTimeOffset? EndedAt, CrawlProblem? Problem, bool HasData)
{
    /// <summary>The crawl before there was one.</summary>
    public static readonly CrawlView NOT_STARTED = new(CrawlState.NotStarted, 0, 0, null, null, null, null, false);

    /// <summary>The items Asana did not share with the latest crawl or Hasana refused to download.</summary>
    public int RefusedItems { get; init; }

    /// <summary>The kinds, goals or portfolios, whose whole list is among them; an import then reads the one an earlier crawl stored.</summary>
    public IReadOnlyList<RawItemKind> RefusedLists { get; init; } = [];

    /// <summary>Whether data every project uses is stored, which gives each project a zip.</summary>
    public bool HasSharedData { get; init; }

    public static CrawlView From(AsanaImport import, CrawlTally tally) => new(import.State, tally.Fetched, tally.Waiting, import.MinutesLeft(tally.Waiting, tally.Now),
        import.WaitsUntil > tally.Now ? import.WaitsUntil : null, import.EndedAt, import.Problem, tally.HasData)
    {
        RefusedItems = tally.Refused,
        RefusedLists = tally.RefusedLists,
        HasSharedData = tally.HasSharedData,
    };
}
