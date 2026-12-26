using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Keeps the statistics PostgreSQL plans queries with current in the database at <paramref name="connectionString" />, which grows for the whole run.</summary>
internal sealed class PlannerStatistics(string connectionString) : IAsyncDisposable
{
    /// <summary>Reads every table that no test holds.</summary>
    private const string READ_TABLES = "ANALYZE (SKIP_LOCKED)";

    private static readonly TimeSpan INTERVAL = TimeSpan.FromSeconds(10);

    private readonly CancellationTokenSource _stopped = new();
    private Task _keeping = Task.CompletedTask;

    public void Start() => _keeping = KeepAsync();

    public async ValueTask DisposeAsync()
    {
        await _stopped.CancelAsync();
        await _keeping.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _stopped.Dispose();
    }

    private async Task KeepAsync()
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync(_stopped.Token);
        await using NpgsqlCommand read = new(READ_TABLES, connection);
        using PeriodicTimer timer = new(INTERVAL);
        while (await timer.WaitForNextTickAsync(_stopped.Token))
            await read.ExecuteNonQueryAsync(_stopped.Token);
    }
}
