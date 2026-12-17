namespace Hasana.Infrastructure.Import;

/// <summary>The queued job that fetches the next items of the crawl started as <paramref name="Run" />.</summary>
internal sealed record CrawlSlice(int Run);
