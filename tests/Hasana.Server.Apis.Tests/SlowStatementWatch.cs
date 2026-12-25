using System.Collections.Concurrent;
using System.Diagnostics;
using Npgsql;
using NpgsqlTypes;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Looks every few seconds at the statements the PostgreSQL server at <paramref name="connectionString" /> has been running for long, and keeps what
///     each waits for, who blocks it, its plan and the load of the machine. It looks from a thread of its own.
/// </summary>
internal sealed class SlowStatementWatch(string connectionString) : IDisposable
{
    private const string FIND_SLOW_STATEMENTS =
        """
        SELECT pid, datname, query_start, extract(epoch FROM clock_timestamp() - query_start)::float8, coalesce(wait_event_type || ' ' || wait_event, 'nothing, it is running'),
            coalesce((SELECT string_agg(blocker.pid || ' (' || blocker.state || '): ' || blocker.query, '; ') FROM pg_stat_activity blocker WHERE blocker.pid = ANY(pg_blocking_pids(slow.pid))), 'nobody'),
            trim(pg_read_file('/proc/loadavg'), E'\n'), query
        FROM pg_stat_activity slow
        WHERE backend_type = 'client backend' AND state = 'active' AND pid <> pg_backend_pid() AND clock_timestamp() - query_start >= @slow AND pid = coalesce(@pid, pid)
        """;

    /// <summary>The settings of a connection that plans: a plan for any parameters, given up after 10 ms of waiting for a lock.</summary>
    private const string PLANNING_OPTIONS = "-c plan_cache_mode=force_generic_plan -c lock_timeout=10";

    /// <summary>How long a statement runs before it is slow.</summary>
    private static readonly TimeSpan SLOW = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan INTERVAL = TimeSpan.FromSeconds(5);

    /// <summary>The longest that waiting for a look and looking take together on a machine that keeps up.</summary>
    private static readonly TimeSpan LONGEST_ROUND = INTERVAL * 2;

    /// <summary>How long after it was last seen a report still names a statement.</summary>
    private static readonly TimeSpan REPORTED_FOR = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<(int Pid, DateTime StartedAt), Sighting> _sightings = new();
    private readonly ConcurrentQueue<(long At, string Text)> _troubles = new();
    private readonly ManualResetEventSlim _stopped = new();
    private Thread? _thread;

    /// <summary>When the last look completed; 0 before the first.</summary>
    private long _lookedAt;

    public void Start()
    {
        _thread = new Thread(Watch) { IsBackground = true, Name = nameof(SlowStatementWatch) };
        _thread.Start();
    }

    public void Dispose()
    {
        _stopped.Set();
        _thread?.Join();
        _stopped.Dispose();
    }

    /// <summary>When the watch last looked, and the slow statements it saw lately on the whole server.</summary>
    public string Report()
    {
        long lookedAt = Volatile.Read(ref _lookedAt);
        if (lookedAt == 0)
            return string.Join(Environment.NewLine, _troubles.Select(trouble => trouble.Text).Prepend("The watch has not completed a look at PostgreSQL yet."));

        TimeSpan sinceLook = Stopwatch.GetElapsedTime(lookedAt);
        List<string> lines = _sightings.Where(seen => Stopwatch.GetElapsedTime(seen.Value.At) < REPORTED_FOR).OrderBy(seen => seen.Key.StartedAt).Select(seen => Describe(seen.Key, seen.Value))
            .Concat(_troubles.Where(trouble => Stopwatch.GetElapsedTime(trouble.At) < REPORTED_FOR).Select(trouble => trouble.Text)).ToList();
        if (lines.Count == 0)
        {
            lines.Add(sinceLook < LONGEST_ROUND
                ? $"PostgreSQL was seen running no statement for over {SLOW.TotalSeconds:0} s in the last {REPORTED_FOR.TotalSeconds:0} s, so the time went outside it."
                : "It saw no slow statement, but one may have run since.");
        }

        return string.Join(Environment.NewLine + Environment.NewLine, lines.Prepend($"The watch last completed a look at PostgreSQL {sinceLook.TotalSeconds:0.0} s ago."));
    }

    /// <summary>Looks once at the statements that have been running for <paramref name="slow" /> or longer, in every process or only in <paramref name="pid" />.</summary>
    public void Look(TimeSpan slow, int? pid = null)
    {
        using NpgsqlConnection connection = new(ConnectionString());
        connection.Open();
        using NpgsqlCommand find = new(FIND_SLOW_STATEMENTS, connection);
        find.Parameters.AddWithValue("slow", slow);
        find.Parameters.Add(new NpgsqlParameter("pid", NpgsqlDbType.Integer) { Value = (object?)pid ?? DBNull.Value });
        using NpgsqlDataReader reader = find.ExecuteReader();
        while (reader.Read())
        {
            (int Pid, DateTime StartedAt) key = (reader.GetInt32(0), reader.GetDateTime(2));
            _sightings[key] = new Sighting
            {
                At = Stopwatch.GetTimestamp(),
                Database = reader.GetString(1),
                SecondsRun = reader.GetDouble(3),
                WaitsFor = reader.GetString(4),
                BlockedBy = reader.GetString(5),
                Load = reader.GetString(6),
                Statement = reader.GetString(7),
                Plan = _sightings.GetValueOrDefault(key)?.Plan,
            };
        }

        Volatile.Write(ref _lookedAt, Stopwatch.GetTimestamp());
    }

    /// <summary>Adds the missing plans of the statements seen, but for those last seen waiting for a lock.</summary>
    public void AddPlans()
    {
        foreach (((int Pid, DateTime StartedAt) key, Sighting sighting) in _sightings)
        {
            if (sighting.Plan is null && !sighting.IsWaitingForLock)
                _sightings[key] = sighting with { Plan = PlanOf(sighting) };
        }
    }

    private static string Describe((int Pid, DateTime StartedAt) key, Sighting sighting) =>
        $"""
        In {sighting.Database}, process {key.Pid} started a statement at {key.StartedAt:HH:mm:ss.f} UTC, last seen {Stopwatch.GetElapsedTime(sighting.At).TotalSeconds:0.0} s ago when it had run for {sighting.SecondsRun:0.0} s. It waited for: {sighting.WaitsFor}. Blocked by: {sighting.BlockedBy}. Load of the machine: {sighting.Load}.
        {sighting.Statement}
        {sighting.Plan ?? (sighting.IsWaitingForLock ? "No plan: it waited for a lock." : "No plan yet.")}
        """;

    private void Watch()
    {
        long startedAt = Stopwatch.GetTimestamp();
        while (!_stopped.Wait(INTERVAL))
        {
            try
            {
                Look(SLOW);
            }
            catch (NpgsqlException exception)
            {
                _troubles.Enqueue((Stopwatch.GetTimestamp(), $"The watch could not look at PostgreSQL: {exception.Message}"));
            }

            TimeSpan taken = Stopwatch.GetElapsedTime(startedAt);
            if (taken > LONGEST_ROUND)
                _troubles.Enqueue((Stopwatch.GetTimestamp(), $"The watch, which looks every {INTERVAL.TotalSeconds:0} s, took {taken.TotalSeconds:0.0} s to look once: the machine or the container was held up."));

            AddPlans();
            startedAt = Stopwatch.GetTimestamp();
        }
    }

    /// <summary>The generic plan PostgreSQL makes now for the statement of <paramref name="sighting" />, whatever its parameters were.</summary>
    private string PlanOf(Sighting sighting)
    {
        try
        {
            using NpgsqlConnection connection = new(ConnectionString(planned: sighting.Database));
            connection.Open();
            using NpgsqlCommand prepare = new($"PREPARE watched AS {sighting.Statement}", connection);
            prepare.ExecuteNonQuery();
            using NpgsqlCommand count = new("SELECT cardinality(parameter_types) FROM pg_prepared_statements WHERE name = 'watched'", connection);
            int parameters = (int)count.ExecuteScalar()!;
            string arguments = parameters == 0 ? string.Empty : $"({string.Join(", ", Enumerable.Repeat("NULL", parameters))})";
            using NpgsqlCommand explain = new($"EXPLAIN EXECUTE watched{arguments}", connection);
            using NpgsqlDataReader reader = explain.ExecuteReader();
            List<string> lines = new() { "A generic plan made afterwards, not the one it ran with:" };
            while (reader.Read())
                lines.Add(reader.GetString(0));

            return string.Join(Environment.NewLine, lines);
        }
        catch (NpgsqlException exception)
        {
            return $"No plan: {exception.Message}";
        }
    }

    /// <summary>The address to look at the server from, or to plan a statement of the database <paramref name="planned" />.</summary>
    private string ConnectionString(string? planned = null)
    {
        NpgsqlConnectionStringBuilder builder = new(connectionString) { Pooling = false, CommandTimeout = (int)INTERVAL.TotalSeconds };
        if (planned is not null)
        {
            builder.Database = planned;
            builder.Options = PLANNING_OPTIONS;
        }

        return builder.ConnectionString;
    }

    /// <summary>What was last seen of a slow statement, and when.</summary>
    private sealed record Sighting
    {
        public required long At { get; init; }

        public required string Database { get; init; }

        public required double SecondsRun { get; init; }

        public required string WaitsFor { get; init; }

        public required string BlockedBy { get; init; }

        public required string Load { get; init; }

        public required string Statement { get; init; }

        /// <summary>The plan, or why there is none; null until it was asked for.</summary>
        public required string? Plan { get; init; }

        public bool IsWaitingForLock => WaitsFor.StartsWith("Lock ", StringComparison.Ordinal);
    }
}
