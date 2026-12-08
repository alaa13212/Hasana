using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Database;

public static class DatabaseMigrator
{
    // Any other advisory lock Hasana takes must use a different key.
    private const long MigrationLockKey = 0x48_61_73_61_6E_61; // "Hasana" in ASCII

    /// <summary>
    /// Brings the database up to this release's schema. Several containers may call this at once:
    /// a PostgreSQL advisory lock lets one migrate while the others wait, then find nothing to do.
    /// </summary>
    public static async Task MigrateAsync(HasanaDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({MigrationLockKey})", cancellationToken);
            try
            {
                await RefuseNewerSchemaAsync(db, cancellationToken);
                await db.Database.MigrateAsync(cancellationToken);
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({MigrationLockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task RefuseNewerSchemaAsync(HasanaDbContext db, CancellationToken cancellationToken)
    {
        var known = db.Database.GetMigrations().ToHashSet();
        var unknown = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Where(m => !known.Contains(m)).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                $"The database schema is newer than this Hasana release: it has migration {unknown[^1]}, which this release does not know. " +
                "Hasana will not start, so the data is not corrupted. Run the release that migrated this database, or a later one.");
        }
    }
}
