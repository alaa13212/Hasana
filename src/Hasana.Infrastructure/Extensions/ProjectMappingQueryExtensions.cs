using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries of the Asana project mapping.</summary>
internal static class ProjectMappingQueryExtensions
{
    /// <summary>The rows of projects the crawl takes: neither unticked nor unavailable.</summary>
    public static IQueryable<ProjectMapping> Crawled(this IQueryable<ProjectMapping> rows) => rows.Where(row => !row.Project.IsExcluded && !row.Project.IsUnavailable);
}
