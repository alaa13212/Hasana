using Hasana.Application.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Hasana.Infrastructure.Database;

/// <summary>
///     Migrates under a PostgreSQL advisory lock, so of several containers starting together one migrates while the
///     others wait and then find nothing to do.
/// </summary>
internal sealed class DatabaseMigrator(HasanaDbContext db) : IDatabaseMigrator
{
    // Any other advisory lock Hasana takes must use a different key.
    private const long MIGRATION_LOCK_KEY = 0x48_61_73_61_6E_61; // "Hasana" in ASCII

    /// <summary>
    ///     Saves <c>jit = off</c> for the role Hasana signs in with, in Hasana's database only. Leaves a <c>jit</c> already saved for that role or database,
    ///     and only warns when the role may not save its own settings.
    /// </summary>
    private const string TURN_JIT_OFF =
        """
        DO $$
        BEGIN
            IF NOT EXISTS (
                SELECT FROM pg_db_role_setting, unnest(setconfig) AS saved
                WHERE setdatabase IN (0, (SELECT oid FROM pg_database WHERE datname = current_database()))
                    AND setrole IN (0, quote_ident(session_user)::regrole) AND saved LIKE 'jit=%') THEN
                EXECUTE format('ALTER ROLE SESSION_USER IN DATABASE %I SET jit = off', current_database());
            END IF;
        EXCEPTION WHEN insufficient_privilege THEN
            RAISE WARNING 'Hasana could not turn JIT off for %: %', session_user, SQLERRM;
        END $$
        """;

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
                await db.Database.ExecuteSqlRawAsync(TURN_JIT_OFF, cancellationToken);
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({MIGRATION_LOCK_KEY})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
            NpgsqlConnection.ClearPool((NpgsqlConnection)db.Database.GetDbConnection());
        }
    }

    public async Task RefuseNewerSchemaAsync(CancellationToken cancellationToken)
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
