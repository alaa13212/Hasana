using System.Collections.Concurrent;
using System.Diagnostics;
using Npgsql;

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
        WHERE backend_type = 'client backend' AND state = 'active' AND pid <> pg_backend_pid() AND clock_timestamp() - query_start >= @slow
        """;

    /// <summary>What a report writes between two statements.</summary>
    public static readonly string BETWEEN_STATEMENTS = Environment.NewLine + Environment.NewLine;

    /// <summary>How long a statement runs before it is slow.</summary>
    private static readonly TimeSpan SLOW = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan INTERVAL = TimeSpan.FromSeconds(5);

    /// <summary>How long after it was last seen a report still names a statement.</summary>
    private static readonly TimeSpan REPORTED_FOR = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<(int Pid, DateTime StartedAt), Sighting> _sightings = new();
    private readonly ConcurrentQueue<(long At, string Text)> _troubles = new();
    private readonly ManualResetEventSlim _stopped = new();
    private Thread? _thread;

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

    /// <summary>The slow statements seen lately, or that there were none.</summary>
    public string Report()
    {
        List<string> lines = _sightings.Values.Where(sighting => Stopwatch.GetElapsedTime(sighting.At) < REPORTED_FOR).OrderBy(sighting => sighting.At).Select(sighting => sighting.Text)
            .Concat(_troubles.Where(trouble => Stopwatch.GetElapsedTime(trouble.At) < REPORTED_FOR).Select(trouble => trouble.Text)).ToList();
        return lines.Count == 0
            ? $"PostgreSQL was seen running no statement for over {SLOW.TotalSeconds:0} s in the last {REPORTED_FOR.TotalSeconds:0} s, so the time went outside it."
            : string.Join(BETWEEN_STATEMENTS, lines);
    }

    /// <summary>Looks once at the statements that have been running for <paramref name="slow" /> or longer.</summary>
    public void Look(TimeSpan slow)
    {
        using NpgsqlConnection connection = new(ConnectionTo(null));
        connection.Open();
        using NpgsqlCommand find = new(FIND_SLOW_STATEMENTS, connection);
        find.Parameters.AddWithValue("slow", slow);
        using NpgsqlDataReader reader = find.ExecuteReader();
        while (reader.Read())
        {
            (int Pid, DateTime StartedAt) key = (reader.GetInt32(0), reader.GetDateTime(2));
            string database = reader.GetString(1);
            string statement = reader.GetString(7);
            string plan = _sightings.TryGetValue(key, out Sighting? earlier) ? earlier.Plan : PlanOf(database, statement);
            string text = $"""
                In {database}, process {key.Pid} had been running a statement for {reader.GetDouble(3):0.0} s. It waited for: {reader.GetString(4)}. Blocked by: {reader.GetString(5)}. Load of the machine: {reader.GetString(6)}.
                {statement}
                {plan}
                """;
            _sightings[key] = new Sighting(Stopwatch.GetTimestamp(), text, plan);
        }
    }

    private void Watch()
    {
        long lookedAt = Stopwatch.GetTimestamp();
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

            TimeSpan taken = Stopwatch.GetElapsedTime(lookedAt);
            lookedAt = Stopwatch.GetTimestamp();
            if (taken > INTERVAL * 2)
                _troubles.Enqueue((lookedAt, $"The watch, which looks every {INTERVAL.TotalSeconds:0} s, took {taken.TotalSeconds:0.0} s to look once: the machine or the container was held up."));
        }
    }

    /// <summary>The plan PostgreSQL makes for <paramref name="statement" /> whatever its parameters are, with the functions it compiles.</summary>
    private string PlanOf(string database, string statement)
    {
        try
        {
            using NpgsqlConnection connection = new(ConnectionTo(database));
            connection.Open();
            using NpgsqlCommand prepare = new($"SET plan_cache_mode = force_generic_plan; PREPARE watched AS {statement}", connection);
            prepare.ExecuteNonQuery();
            using NpgsqlCommand count = new("SELECT cardinality(parameter_types) FROM pg_prepared_statements WHERE name = 'watched'", connection);
            int parameters = (int)count.ExecuteScalar()!;
            string arguments = parameters == 0 ? string.Empty : $"({string.Join(", ", Enumerable.Repeat("NULL", parameters))})";
            using NpgsqlCommand explain = new($"EXPLAIN EXECUTE watched{arguments}", connection);
            using NpgsqlDataReader reader = explain.ExecuteReader();
            List<string> lines = new();
            while (reader.Read())
                lines.Add(reader.GetString(0));

            return string.Join(Environment.NewLine, lines);
        }
        catch (NpgsqlException exception)
        {
            return $"No plan: {exception.Message}";
        }
    }

    private string ConnectionTo(string? database)
    {
        NpgsqlConnectionStringBuilder builder = new(connectionString) { Pooling = false, CommandTimeout = (int)INTERVAL.TotalSeconds };
        if (database is not null)
            builder.Database = database;

        return builder.ConnectionString;
    }

    /// <summary>What was last seen of a slow statement, and when.</summary>
    private sealed record Sighting(long At, string Text, string Plan);
}
