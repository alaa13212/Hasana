using Hasana.Application.About;
using Microsoft.AspNetCore.Hosting;

namespace Hasana.Server.Apis.Tests;

public sealed class MigrateCommandTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task With_automatic_migration_off_the_migrate_command_brings_the_schema_up()
    {
        string database = await postgres.CreateDatabaseAsync();
        await using HasanaServer server = new(database, MigrateOnStartOff);
        IAboutService about = server.Api<IAboutService>();
        await Assert.ThrowsAnyAsync<Exception>(() => about.GetAboutAsync(Ct));

        Assert.Equal(ExitCodes.SUCCESS, await HasanaImage.RunAsync(database, MigrateCommand.NAME));

        Assert.Equal(TestDatabase.LATEST_SCHEMA, (await about.GetAboutAsync(Ct)).Schema);
    }

    [Fact]
    public async Task The_migrate_command_succeeds_with_nothing_pending()
    {
        string database = await postgres.CreateDatabaseAsync();
        Assert.Equal(ExitCodes.SUCCESS, await HasanaImage.RunAsync(database, MigrateCommand.NAME));

        Assert.Equal(ExitCodes.SUCCESS, await HasanaImage.RunAsync(database, MigrateCommand.NAME));
    }

    [Fact]
    public async Task The_migrate_command_fails_on_a_schema_newer_than_it_knows()
    {
        string database = await postgres.CreateDatabaseAsync();
        Assert.Equal(ExitCodes.SUCCESS, await HasanaImage.RunAsync(database, MigrateCommand.NAME));
        await TestDatabase.MigrateAsANewerReleaseWouldAsync(database, Ct);

        Assert.Equal(ExitCodes.FAILURE, await HasanaImage.RunAsync(database, MigrateCommand.NAME));
    }

    [Fact]
    public async Task With_automatic_migration_off_a_server_still_refuses_a_schema_newer_than_it_knows()
    {
        string database = await postgres.CreateDatabaseAsync();
        Assert.Equal(ExitCodes.SUCCESS, await HasanaImage.RunAsync(database, MigrateCommand.NAME));
        await TestDatabase.MigrateAsANewerReleaseWouldAsync(database, Ct);

        await using HasanaServer older = new(database, MigrateOnStartOff);
        InvalidOperationException refusal = Assert.Throws<InvalidOperationException>(() => older.CreateClient());
        Assert.Contains("schema is newer than this Hasana release", refusal.Message);
    }

    private static void MigrateOnStartOff(IWebHostBuilder builder) =>
        builder.UseSetting(InstallConfiguration.MIGRATE_ON_START_KEY, "false");
}
