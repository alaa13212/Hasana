namespace Hasana.Application.Import;

/// <summary>What a crawl's view counts, as of <paramref name="Now" />.</summary>
public readonly record struct CrawlTally(int Fetched, int Waiting, bool HasData, DateTimeOffset Now);
