using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>What a crawl's view counts, as of <paramref name="Now" />.</summary>
public readonly record struct CrawlTally(int Fetched, int Waiting, bool HasData, DateTimeOffset Now)
{
    /// <summary>The items Asana did not share or Hasana refused to download.</summary>
    public int Refused { get; init; }

    /// <summary>The kinds, goals or portfolios, whose whole list is among them.</summary>
    public required IReadOnlyList<RawItemKind> RefusedLists { get; init; }

    /// <summary>Whether data every project uses is stored.</summary>
    public bool HasSharedData { get; init; }
}
