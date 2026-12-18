namespace Hasana.Application.Import;

/// <summary>What a crawl's view counts, as of <paramref name="Now" />.</summary>
public readonly record struct CrawlTally(int Fetched, int Waiting, bool HasData, DateTimeOffset Now)
{
    /// <summary>The items Asana did not share.</summary>
    public int Refused { get; init; }

    /// <summary>Whether data every project uses is stored.</summary>
    public bool HasSharedData { get; init; }
}
