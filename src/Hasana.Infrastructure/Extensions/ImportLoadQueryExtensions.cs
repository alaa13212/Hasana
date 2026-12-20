using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries of the loads of the Raw crawl into Hasana.</summary>
internal static class ImportLoadQueryExtensions
{
    /// <summary>The loads that are still running.</summary>
    public static IQueryable<ImportLoad> Running(this IQueryable<ImportLoad> loads) => loads.Where(load => load.State == ImportLoadState.Running);

    /// <summary>The loads of <paramref name="kind" /> whose work stays in Hasana.</summary>
    public static IQueryable<ImportLoad> Kept(this IQueryable<ImportLoad> loads, ImportLoadKind kind) => loads.Where(load => load.IsKept && load.Kind == kind);
}
