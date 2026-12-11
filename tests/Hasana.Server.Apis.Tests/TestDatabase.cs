using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Direct access to a test database, beside the server.</summary>
internal static class TestDatabase
{
    public const string LATEST_SCHEMA = "20261211160905_AddAssignmentVisibilityAndProjectMembers";

    public static HasanaDbContext Open(string database)
    {
        DbContextOptionsBuilder<HasanaDbContext> options = new();
        HasanaDatabase.Configure(options, database);
        return new HasanaDbContext(options.Options);
    }

    /// <summary>Records a migration this release does not know, as a newer release migrating the database would.</summary>
    public static async Task MigrateAsANewerReleaseWouldAsync(string database, CancellationToken cancellationToken)
    {
        await using HasanaDbContext db = Open(database);
        await db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "__EFMigrationsHistory" VALUES ('99991231000000_FromTheFuture', '99.0.0')""", cancellationToken);
    }
}
