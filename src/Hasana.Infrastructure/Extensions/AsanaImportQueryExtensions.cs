using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the one import from Asana.</summary>
internal static class AsanaImportQueryExtensions
{
    /// <summary>Refuses with <see cref="Refusal.ImportClosed" /> once the import was closed.</summary>
    public static async Task RequireOpenImportAsync(this HasanaDbContext db, CancellationToken cancellationToken)
    {
        if (await db.AsanaImports.AsNoTracking().AnyAsync(import => import.ClosedAt != null, cancellationToken))
            throw new RefusedException(Refusal.ImportClosed);
    }

    /// <summary>The Asana projects a finished bulk import or later import brought into Hasana, by their ids.</summary>
    public static IQueryable<long> ImportedProjectIds(this HasanaDbContext db) =>
        db.ImportLoadProjects.Where(project => project.IsDone && project.Load.State == ImportLoadState.Finished && project.Load.Kind != ImportLoadKind.Trial).Select(project => project.ProjectId);
}
