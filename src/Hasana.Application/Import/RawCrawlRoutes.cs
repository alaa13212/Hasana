using Hasana.Domain.Extensions;

namespace Hasana.Application.Import;

/// <summary>Where the import page lives and where a project's Raw crawl is downloaded from.</summary>
public static class RawCrawlRoutes
{
    /// <summary>The page where a workspace admin imports from Asana.</summary>
    public const string PAGE = "/admin/import";

    /// <summary>The start of the download addresses.</summary>
    public const string PREFIX = "raw-crawl";

    /// <summary>The address of the zip of the project with <paramref name="projectId" />.</summary>
    public static string PathOf(long projectId) => $"{PREFIX}/{projectId.ToInvariantString()}";
}
