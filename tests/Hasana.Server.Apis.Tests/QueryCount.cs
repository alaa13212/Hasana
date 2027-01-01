using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Records what a server sends its database and counts the queries, leaving out its writes.</summary>
internal sealed partial class QueryCount : DbCommandInterceptor
{
    /// <summary>The settings of a connection that plans a whole read of a table only where no index narrows it.</summary>
    private const string INDEXED_OPTIONS = "-c enable_seqscan=off";

    private readonly ConcurrentQueue<SentStatement> _sent = new();

    /// <summary>The queries of the last <see cref="OfAsync" />.</summary>
    private IEnumerable<SentStatement> Queries => _sent.Where(statement => statement.IsQuery);

    /// <summary>Starts a workspace whose server has its queries counted, without background jobs that would add their own.</summary>
    public async Task<TestWorkspace> StartWorkspaceAsync(PostgresContainer postgres) => Counted(await TestWorkspace.StartAsync(postgres));

    /// <summary>The same for a test that reads no rows but its own.</summary>
    public async Task<TestWorkspace> StartAloneAsync(PostgresContainer postgres) => Counted(await TestWorkspace.StartAloneAsync(postgres));

    /// <summary>How many queries <paramref name="call" /> sends.</summary>
    public async Task<int> OfAsync(Func<Task> call)
    {
        await RecordAsync(call);
        return Queries.Count();
    }

    /// <summary>The text of every statement <paramref name="call" /> sends, reads and writes alike, in order.</summary>
    public async Task<IReadOnlyList<string>> StatementsOfAsync(Func<Task> call)
    {
        await RecordAsync(call);
        return _sent.Select(statement => statement.Text).ToList();
    }

    /// <summary>
    ///     How often each read of somebody's standing and of the team tree that <paramref name="call" /> sends comes again with no lock and no write of people, teams or memberships since; a read
    ///     outside a transaction counts only when <paramref name="isRead" />.
    /// </summary>
    public async Task<IReadOnlyList<int>> RightsReadsAsync(Func<Task> call, bool isRead)
    {
        await RecordAsync(call);
        List<int> counts = new();
        Dictionary<string, int> known = new();
        bool isCounted = isRead;
        foreach (SentStatement statement in _sent)
        {
            if (LockOrRightsWrite().IsMatch(statement.Text))
            {
                counts.AddRange(known.Values);
                known.Clear();
                isCounted = true;
            }
            else if (isCounted && RightsRead().IsMatch(statement.Text))
            {
                string asked = $"{statement.Text} {string.Join(' ', statement.Parameters.Select(parameter => parameter.Value))}";
                known[asked] = known.GetValueOrDefault(asked) + 1;
            }
        }

        return [.. counts, .. known.Values];
    }

    /// <summary>How many queries of the last <see cref="OfAsync" /> read <paramref name="table" />.</summary>
    public int OfTable(string table) => Queries.Count(query => query.Text.Contains($"FROM {table} AS ", StringComparison.Ordinal));

    /// <summary>How many queries of the last <see cref="OfAsync" /> hold <paramref name="text" />.</summary>
    public int OfText(string text) => Queries.Count(query => query.Text.ReplaceLineEndings("\n").Contains(text, StringComparison.Ordinal));

    /// <summary>The parts of the plans of the last <see cref="OfAsync" /> that go through every row of <paramref name="table" />, though PostgreSQL is told to avoid it.</summary>
    public async Task<IReadOnlyList<string>> WholeReadsAsync(string connectionString, string table)
    {
        NpgsqlConnectionStringBuilder builder = new(connectionString) { Pooling = false, Options = INDEXED_OPTIONS };
        await using NpgsqlConnection connection = new(builder.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        List<string> found = new();
        foreach (SentStatement query in Queries.Where(query => query.Text.Contains($" {table} AS ", StringComparison.Ordinal)))
        {
            await using NpgsqlCommand explain = new($"EXPLAIN (FORMAT JSON) {query.Text}", connection);
            explain.Parameters.AddRange(query.Parameters.Select(parameter => parameter.Clone()).ToArray());
            using JsonDocument plan = JsonDocument.Parse((string)(await explain.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
            found.AddRange(NodesOf(plan.RootElement[0].GetProperty("Plan")).Where(node => IsWholeRead(node, table)).Select(node => node.GetRawText()));
        }

        return found;
    }

    /// <summary>The queries of the last <see cref="OfAsync" /> that ask whether an id is among those of many tasks, as a value or beside another condition.</summary>
    public IReadOnlyList<string> AskingAmongTasks() => Queries.Select(query => query.Text).Where(query => AmongTasks().IsMatch(query)).ToList();

    /// <summary>How many queries of the last <see cref="OfAsync" /> hold a match of <paramref name="pattern" />.</summary>
    public int OfPattern(Regex pattern) => Queries.Count(query => pattern.IsMatch(query.Text));

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData.CommandSource != CommandSource.SaveChanges);
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(command, false);
        return ValueTask.FromResult(result);
    }

    [GeneratedRegex(@"(,|\bSELECT|\bOR) \w+\.\w+ IN \(\s*SELECT \w+\.id\s+FROM tasks AS ")]
    private static partial Regex AmongTasks();

    [GeneratedRegex(@"\bFOR (NO KEY )?UPDATE\b|\bFOR (KEY )?SHARE\b|LOCK TABLE|pg_advisory|(INSERT INTO|UPDATE|DELETE FROM) (people|teams|team_memberships)\b")]
    private static partial Regex LockOrRightsWrite();

    /// <summary>A read of a person's memberships, of whether they are an active Workspace admin, or of the team tree.</summary>
    [GeneratedRegex(@"^SELECT (t\.team_id, t\.person_id, t\.role\s+FROM team_memberships AS t\s+WHERE t\.person_id = \S+|EXISTS \(\s*SELECT 1\s+FROM people AS p\s+WHERE p\.is_workspace_admin AND [^()]*\)|p\.is_workspace_admin AND p\.deactivated_at IS NULL, s\.team_id, s\.role[\s\S]*FROM team_memberships AS t\s+WHERE t\.person_id = \S+[\s\S]*WHERE p\.id = \S+|t\.id, t\.parent_id\s+FROM teams AS t)\s*$")]
    private static partial Regex RightsRead();

    private TestWorkspace Counted(TestWorkspace workspace)
    {
        workspace.Server.Intercept(this);
        return workspace;
    }

    private async Task RecordAsync(Func<Task> call)
    {
        _sent.Clear();
        await call();
    }

    private void Record(DbCommand command, bool isQuery) =>
        _sent.Enqueue(new SentStatement(command.CommandText, command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone()).ToArray(), isQuery));

    private static IEnumerable<JsonElement> NodesOf(JsonElement node) =>
        node.TryGetProperty("Plans", out JsonElement below) ? below.EnumerateArray().SelectMany(NodesOf).Prepend(node) : [node];

    private static bool IsWholeRead(JsonElement node, string table) =>
        node.TryGetProperty("Relation Name", out JsonElement name) && name.GetString() == table && !node.TryGetProperty("Index Cond", out _) && !node.TryGetProperty("Recheck Cond", out _);

    /// <summary>A statement as it was sent.</summary>
    private sealed record SentStatement(string Text, NpgsqlParameter[] Parameters, bool IsQuery);
}
