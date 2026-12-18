namespace Hasana.Application.Import;

/// <summary>Writes a project's Raw crawl as a zip; refuses anyone but a workspace admin.</summary>
public interface IRawCrawlDownloadService
{
    /// <summary>The download of the project with <paramref name="projectId" />; null when there is no such project or nothing of it is stored.</summary>
    Task<RawCrawlZip?> OpenAsync(long projectId, CancellationToken cancellationToken);
}
