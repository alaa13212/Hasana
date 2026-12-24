using System.Text.Json;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

public sealed class PostgresContainerTests(PostgresContainer postgres)
{
    private const int CLIENTS_AT_ONCE = 20_000;

    private static readonly TimeSpan CLOSE_TIMEOUT = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromMilliseconds(50);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_pool_the_tests_can_fill_at_once_fits_in_PostgreSQL()
    {
        int parallelTests = ParallelTestsOfThisRun();
        int sharedPool = new NpgsqlConnectionStringBuilder(postgres.SharedDatabase).MaxPoolSize;
        int isolatedPool;
        await using (IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync())
            isolatedPool = new NpgsqlConnectionStringBuilder(database.ConnectionString).MaxPoolSize;

        Assert.True(
            sharedPool + parallelTests * isolatedPool + PostgresContainer.ADMIN_CONNECTIONS <= await MaxConnectionsAsync(),
            $"A shared pool of {sharedPool} and {parallelTests} isolated pools of {isolatedPool} can pass PostgreSQL's max_connections.");
    }

    [Fact]
    public async Task A_returned_isolated_database_keeps_no_connection_open()
    {
        int backend;
        await using (IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync())
            backend = await ScalarAsync<int>(database.ConnectionString, new NpgsqlCommand("SELECT pg_backend_pid()"));

        long start = TimeProvider.System.GetTimestamp();
        bool isOpen = await IsOpenAsync(backend);
        while (isOpen && TimeProvider.System.GetElapsedTime(start) < CLOSE_TIMEOUT)
        {
            await Task.Delay(POLL_INTERVAL, TimeProvider.System, Ct);
            isOpen = await IsOpenAsync(backend);
        }

        Assert.False(isOpen, $"The returned isolated database's connection {backend} stayed open for {CLOSE_TIMEOUT}.");
    }

    [Fact]
    public async Task A_server_whose_clients_were_made_by_many_tests_at_once_stops_cleanly()
    {
        HasanaServer server = new(postgres.SharedDatabase, HasanaServer.WebOnly);
        server.CreateClient();

        Parallel.For(0, CLIENTS_AT_ONCE, client => _ = client % 2 == 0 ? server.CreateClient() : server.CreateDefaultClient());

        await server.DisposeAsync();
    }

    private static int ParallelTestsOfThisRun()
    {
        using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "xunit.runner.json")));
        return settings.RootElement.GetProperty("maxParallelThreads").GetInt32();
    }

    private async Task<int> MaxConnectionsAsync() => int.Parse(await ScalarAsync<string>(postgres.SharedDatabase, new NpgsqlCommand("SHOW max_connections")));

    private Task<bool> IsOpenAsync(int backend)
    {
        NpgsqlCommand command = new("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE pid = @backend)");
        command.Parameters.AddWithValue("backend", backend);
        return ScalarAsync<bool>(postgres.SharedDatabase, command);
    }

    /// <summary>Runs <paramref name="command" /> on a new connection to <paramref name="database" /> and disposes it.</summary>
    private static async Task<T> ScalarAsync<T>(string database, NpgsqlCommand command)
    {
        await using (command)
        {
            await using NpgsqlConnection connection = new(database);
            await connection.OpenAsync(Ct);
            command.Connection = connection;
            return (T)(await command.ExecuteScalarAsync(Ct))!;
        }
    }
}
