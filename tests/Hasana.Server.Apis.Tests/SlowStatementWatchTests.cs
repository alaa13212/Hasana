using Npgsql;

namespace Hasana.Server.Apis.Tests;

public sealed class SlowStatementWatchTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_running_statement_is_reported_with_what_it_waits_for_and_its_plan()
    {
        await using NpgsqlConnection connection = new(postgres.SharedDatabase);
        await connection.OpenAsync(Ct);
        await using NpgsqlCommand sleep = new("SELECT pg_sleep($1) AS watched_sleep", connection) { Parameters = { new NpgsqlParameter { Value = 60.0 } } };
        using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task sleeping = sleep.ExecuteNonQueryAsync(ended.Token);

        string report = await ReportNamingAsync("watched_sleep");

        await ended.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => sleeping);
        Assert.Contains("It waited for: Timeout PgSleep. Blocked by: nobody.", report);
        Assert.Contains("Result  (cost=", report);
    }

    [Fact]
    public async Task A_statement_held_by_a_lock_is_reported_with_the_statement_that_holds_it()
    {
        long key = postgres.NextUniqueId();
        await using NpgsqlConnection holder = new(postgres.SharedDatabase);
        await holder.OpenAsync(Ct);
        await using NpgsqlTransaction held = await holder.BeginTransactionAsync(Ct);
        await using NpgsqlCommand hold = new($"SELECT pg_advisory_xact_lock(746, {key}) AS holding_lock", holder, held);
        await hold.ExecuteNonQueryAsync(Ct);
        await using NpgsqlConnection waiter = new(postgres.SharedDatabase);
        await waiter.OpenAsync(Ct);
        await using NpgsqlCommand wait = new($"SELECT pg_advisory_xact_lock(746, {key}) AS wanting_lock", waiter);
        Task waiting = wait.ExecuteNonQueryAsync(Ct);

        string report = await ReportNamingAsync("wanting_lock");

        await held.RollbackAsync(Ct);
        await waiting;
        Assert.Contains("It waited for: Lock advisory. Blocked by:", report);
        Assert.Contains("(idle in transaction): SELECT pg_advisory_xact_lock(746, " + key + ") AS holding_lock", report);
    }

    /// <summary>What a watch reports of the statement that contains <paramref name="name" />, once it has seen it.</summary>
    private async Task<string> ReportNamingAsync(string name)
    {
        using SlowStatementWatch watch = new(postgres.SharedDatabase);
        while (true)
        {
            watch.Look(TimeSpan.Zero);
            if (watch.Report().Split(SlowStatementWatch.BETWEEN_STATEMENTS).SingleOrDefault(statement => statement.Contains(name)) is { } report)
                return report;

            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Ct);
        }
    }
}
