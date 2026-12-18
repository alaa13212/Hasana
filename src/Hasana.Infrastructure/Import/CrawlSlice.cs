namespace Hasana.Infrastructure.Import;

/// <summary>The queued job that fetches the next items of the crawl started as <paramref name="Run" />, as its slice number <paramref name="Number" />.</summary>
internal sealed record CrawlSlice(int Run, int Number);
