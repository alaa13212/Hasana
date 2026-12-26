using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

public sealed class DatabaseMigratorTests(PostgresContainer postgres)
{
    private const string FORGET_ROLE_JIT = "DO $$ BEGIN EXECUTE format('ALTER ROLE SESSION_USER IN DATABASE %I RESET jit', current_database()); END $$";
    private const string TURN_DATABASE_JIT_ON = "DO $$ BEGIN EXECUTE format('ALTER DATABASE %I SET jit = on', current_database()); END $$";
    private const string FORGET_DATABASE_JIT = "DO $$ BEGIN EXECUTE format('ALTER DATABASE %I RESET jit', current_database()); END $$";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preparing_the_database_turns_JIT_off_for_every_later_connection()
    {
        await using IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync();
        await using HasanaDbContext db = await OpenWithoutJitSettingAsync(database.ConnectionString);

        await new DatabaseMigrator(db).MigrateAsync(Ct);

        Assert.Equal("off from database user", await ReadJitAsync(db));
        await using HasanaDbContext own = TestDatabase.Open(new NpgsqlConnectionStringBuilder(database.ConnectionString) { Options = "-c jit=on" }.ConnectionString);
        Assert.Equal("on from client", await ReadJitAsync(own));
    }

    [Fact]
    public async Task Preparing_the_database_keeps_the_JIT_setting_an_install_chose()
    {
        await using IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync();
        await using HasanaDbContext db = await OpenWithoutJitSettingAsync(database.ConnectionString);
        await db.Database.ExecuteSqlRawAsync(TURN_DATABASE_JIT_ON, Ct);
        try
        {
            await new DatabaseMigrator(db).MigrateAsync(Ct);

            Assert.Equal("on from database", await ReadJitAsync(db));
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync(FORGET_DATABASE_JIT, Ct);
        }
    }

    [Fact]
    public async Task A_backup_restores_every_index_and_constraint() => Assert.Empty(await postgres.RestoreBackupAsync());

    private static async Task<HasanaDbContext> OpenWithoutJitSettingAsync(string database)
    {
        HasanaDbContext db = TestDatabase.Open(database);
        await db.Database.ExecuteSqlRawAsync(FORGET_ROLE_JIT, Ct);
        return db;
    }

    private static Task<string> ReadJitAsync(HasanaDbContext db) =>
        db.Database.SqlQuery<string>($"""SELECT setting || ' from ' || source AS "Value" FROM pg_settings WHERE name = 'jit'""").SingleAsync(Ct);
}
