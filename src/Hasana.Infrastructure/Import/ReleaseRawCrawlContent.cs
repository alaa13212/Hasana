namespace Hasana.Infrastructure.Import;

/// <summary>The queued job that deletes the content of deleted Raw crawl items from storage.</summary>
internal sealed record ReleaseRawCrawlContent(string[] Keys);
