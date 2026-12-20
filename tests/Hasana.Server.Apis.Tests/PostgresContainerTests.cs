using System.Text.Json;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

public sealed class PostgresContainerTests(PostgresContainer postgres)
{
    private static readonly TimeSpan CLOSE_TIMEOUT = TimeSpan.FromSeconds(10);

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
        {
            await using NpgsqlConnection connection = new(database.ConnectionString);
            await connection.OpenAsync(Ct);
            await using NpgsqlCommand command = new("SELECT pg_backend_pid()", connection);
            backend = (int)(await command.ExecuteScalarAsync(Ct))!;
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(CLOSE_TIMEOUT);
        while (await IsOpenAsync(backend))
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, timeout.Token);
    }

    private static int ParallelTestsOfThisRun()
    {
        using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "xunit.runner.json")));
        return settings.RootElement.GetProperty("maxParallelThreads").GetInt32();
    }

    private async Task<int> MaxConnectionsAsync()
    {
        await using NpgsqlConnection connection = new(postgres.SharedDatabase);
        await connection.OpenAsync(Ct);
        await using NpgsqlCommand command = new("SHOW max_connections", connection);
        return int.Parse((string)(await command.ExecuteScalarAsync(Ct))!);
    }

    private async Task<bool> IsOpenAsync(int backend)
    {
        await using NpgsqlConnection connection = new(postgres.SharedDatabase);
        await connection.OpenAsync(Ct);
        await using NpgsqlCommand command = new("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE pid = @backend)", connection);
        command.Parameters.AddWithValue("backend", backend);
        return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }
}
