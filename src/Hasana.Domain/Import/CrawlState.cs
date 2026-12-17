namespace Hasana.Domain.Import;

/// <summary>Where the crawl of Asana stands.</summary>
public enum CrawlState
{
    NotStarted,

    Running,

    /// <summary>A workspace admin stopped it.</summary>
    Stopped,

    Finished,

    Failed,
}
