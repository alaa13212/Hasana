using System.Collections.Concurrent;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Direct access to a test database, beside the server.</summary>
internal static class TestDatabase
{
    private const string FUTURE_MIGRATION = "99991231000000_FromTheFuture";

    private static readonly ConcurrentDictionary<string, DbContextOptions<HasanaDbContext>> OPTIONS = new();

    public static HasanaDbContext Open(string database) => new(OPTIONS.GetOrAdd(database, BuildOptions));

    /// <summary>Records a migration this release does not know, as a newer release migrating the database would.</summary>
    public static async Task MigrateAsANewerReleaseWouldAsync(string database, CancellationToken cancellationToken)
    {
        await using HasanaDbContext db = Open(database);
        await db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "__EFMigrationsHistory" VALUES ({FUTURE_MIGRATION}, '99.0.0')""", cancellationToken);
    }

    /// <summary>Undoes <see cref="MigrateAsANewerReleaseWouldAsync" />.</summary>
    public static async Task ForgetTheNewerReleaseAsync(string database, CancellationToken cancellationToken)
    {
        await using HasanaDbContext db = Open(database);
        await db.Database.ExecuteSqlAsync(
            $"""DELETE FROM "__EFMigrationsHistory" WHERE migration_id = {FUTURE_MIGRATION}""", cancellationToken);
    }

    private static DbContextOptions<HasanaDbContext> BuildOptions(string database)
    {
        DbContextOptionsBuilder<HasanaDbContext> options = new();
        CompiledQueries.Share(HasanaDatabase.Configure(options, database));
        return options.Options;
    }
}
