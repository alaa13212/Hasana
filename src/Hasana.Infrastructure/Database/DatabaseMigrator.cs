using Hasana.Application.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Database;

/// <summary>
///     Migrates under a PostgreSQL advisory lock, so of several containers starting together one migrates while the
///     others wait and then find nothing to do.
/// </summary>
internal sealed class DatabaseMigrator(HasanaDbContext db) : IDatabaseMigrator
{
    // Any other advisory lock Hasana takes must use a different key.
    private const long MIGRATION_LOCK_KEY = 0x48_61_73_61_6E_61; // "Hasana" in ASCII

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({MIGRATION_LOCK_KEY})", cancellationToken);
            try
            {
                await RefuseNewerSchemaAsync(cancellationToken);
                await db.Database.MigrateAsync(cancellationToken);
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({MIGRATION_LOCK_KEY})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task RefuseNewerSchemaAsync(CancellationToken cancellationToken)
    {
        HashSet<string> known = db.Database.GetMigrations().ToHashSet();
        List<string> unknown = (await db.Database.GetAppliedMigrationsAsync(cancellationToken))
            .Where(migration => !known.Contains(migration))
            .ToList();
        if (unknown.Count == 0)
            return;

        throw new InvalidOperationException(
            $"The database schema is newer than this Hasana release: it has migration {unknown[^1]}, which this release does not know. " +
            "Hasana will not start, so the data is not corrupted. Run the release that migrated this database, or a later one.");
    }
}
