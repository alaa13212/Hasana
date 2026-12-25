using Npgsql;

namespace Hasana.Server.Apis.Tests;

public sealed class SlowStatementWatchTests(PostgresContainer postgres)
{
    private const string NOTHING_RAN = "so the time went outside it";

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_running_statement_is_reported_with_what_it_waits_for_and_its_plan()
    {
        await using NpgsqlConnection connection = new(postgres.SharedDatabase);
        await connection.OpenAsync(Ct);
        await using NpgsqlCommand sleep = new("SELECT pg_sleep($1) WHERE $1 > 0", connection);
        sleep.Parameters.Add(new NpgsqlParameter { Value = 60.0 });
        using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task sleeping = sleep.ExecuteNonQueryAsync(ended.Token);

        string report = await ReportOnAsync(connection.ProcessID, "It waited for: Timeout PgSleep. Blocked by: nobody.");

        await ended.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => sleeping);
        Assert.Matches(@"started a statement at \d\d:\d\d:\d\d\.\d UTC, last seen \d+\.\d s ago", report);
        Assert.Contains("A generic plan made afterwards", report);
        Assert.Contains("One-Time Filter: ($1 >", report);
    }

    [Fact]
    public async Task A_statement_held_by_a_lock_is_reported_with_the_statement_that_holds_it_and_never_planned()
    {
        long key = postgres.NextUniqueId();
        await using NpgsqlConnection holder = new(postgres.SharedDatabase);
        await holder.OpenAsync(Ct);
        await using NpgsqlTransaction held = await holder.BeginTransactionAsync(Ct);
        await using NpgsqlCommand hold = new($"SELECT pg_advisory_xact_lock(746, {key}) AS holding_lock", holder, held);
        await hold.ExecuteNonQueryAsync(Ct);
        await using NpgsqlConnection waiter = new(postgres.SharedDatabase);
        await waiter.OpenAsync(Ct);
        await using NpgsqlCommand wait = new($"SELECT pg_advisory_xact_lock(746, {key})", waiter);
        Task waiting = wait.ExecuteNonQueryAsync(Ct);

        string report = await ReportOnAsync(waiter.ProcessID, $"It waited for: Lock advisory. Blocked by: {holder.ProcessID} (idle in transaction): {hold.CommandText}.");

        await held.RollbackAsync(Ct);
        await waiting;
        Assert.Contains("No plan: it waited for a lock.", report);
    }

    [Fact]
    public async Task Only_a_watch_that_has_looked_says_that_nothing_ran()
    {
        await using NpgsqlConnection idle = new(postgres.SharedDatabase);
        await idle.OpenAsync(Ct);
        using SlowStatementWatch watch = new(postgres.SharedDatabase);

        Assert.DoesNotContain(NOTHING_RAN, watch.Report());

        watch.Look(TimeSpan.Zero, idle.ProcessID);
        Assert.Contains(NOTHING_RAN, watch.Report());
    }

    /// <summary>What a watch of the process <paramref name="pid" /> alone reports, plans included, once it has seen <paramref name="wait" />.</summary>
    private async Task<string> ReportOnAsync(int pid, string wait)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TIMEOUT);
        using SlowStatementWatch watch = new(postgres.SharedDatabase);
        do
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, timeout.Token);
            watch.Look(TimeSpan.Zero, pid);
        } while (!watch.Report().Contains(wait));

        watch.AddPlans();
        return watch.Report();
    }
}
