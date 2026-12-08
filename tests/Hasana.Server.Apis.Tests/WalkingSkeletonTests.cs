using Npgsql;

namespace Hasana.Server.Apis.Tests;

public sealed class WalkingSkeletonTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_shell_fetches_the_release_and_schema_through_the_API()
    {
        await using var server = await HasanaServer.StartAsync(postgres);
        var client = server.CreateClient();

        var about = await client.GetFromJsonAsync<AboutResponse>("/api/v1/about", Ct);

        Assert.Equal("0.1.0", about!.Version);
        Assert.EndsWith("_Initial", about.Schema);
        Assert.Contains("_framework/blazor.webassembly.js", await client.GetStringAsync("/", Ct));
    }

    [Fact]
    public async Task Two_servers_starting_together_migrate_once()
    {
        var database = await postgres.CreateDatabaseAsync();
        await using var first = new HasanaServer(database);
        await using var second = new HasanaServer(database);

        var clients = await Task.WhenAll(Task.Run(first.CreateClient, Ct), Task.Run(second.CreateClient, Ct));

        foreach (var client in clients)
        {
            Assert.EndsWith("_Initial", (await client.GetFromJsonAsync<AboutResponse>("/api/v1/about", Ct))!.Schema);
        }
    }

    [Fact]
    public async Task A_server_refuses_to_start_on_a_schema_newer_than_it_knows()
    {
        var database = await postgres.CreateDatabaseAsync();
        await using (var current = new HasanaServer(database))
        {
            current.CreateClient();
        }

        await MigrateAsANewerReleaseWould(database);

        await using var older = new HasanaServer(database);
        var refusal = Assert.Throws<InvalidOperationException>(() => older.CreateClient());
        Assert.Contains("schema is newer than this Hasana release", refusal.Message);
    }

    private static async Task MigrateAsANewerReleaseWould(string database)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            """INSERT INTO "__EFMigrationsHistory" VALUES ('99991231000000_FromTheFuture', '99.0.0')""", connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
