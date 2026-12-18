namespace Hasana.Application.Import;

/// <summary>Which Raw crawl data to delete.</summary>
public sealed class RawCrawlDeletion
{
    /// <summary>The id of the project whose data is deleted; null for all of it.</summary>
    public long? ProjectId { get; set; }
}
