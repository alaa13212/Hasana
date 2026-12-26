using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Counts the queries a server sends its database, leaving out its writes.</summary>
internal sealed partial class QueryCount : DbCommandInterceptor
{
    /// <summary>The settings of a connection that plans a whole read of a table only where no index narrows it.</summary>
    private const string INDEXED_OPTIONS = "-c enable_seqscan=off";

    private readonly ConcurrentQueue<SentQuery> _sent = new();

    /// <summary>Starts a workspace whose server has its queries counted, without background jobs that would add their own.</summary>
    public Task<TestWorkspace> StartWorkspaceAsync(PostgresContainer postgres) => TestWorkspace.StartAsync(postgres, CountOn);

    /// <summary>The same on a database no other test uses.</summary>
    public Task<TestWorkspace> StartIsolatedWorkspaceAsync(PostgresContainer postgres) => TestWorkspace.StartIsolatedAsync(postgres, CountOn);

    /// <summary>How many queries <paramref name="call" /> sends.</summary>
    public async Task<int> OfAsync(Func<Task> call)
    {
        _sent.Clear();
        await call();
        return _sent.Count;
    }

    /// <summary>How many queries of the last <see cref="OfAsync" /> read <paramref name="table" />.</summary>
    public int OfTable(string table) => _sent.Count(query => query.Text.Contains($"FROM {table} AS ", StringComparison.Ordinal));

    /// <summary>How many queries of the last <see cref="OfAsync" /> hold <paramref name="text" />.</summary>
    public int OfText(string text) => _sent.Count(query => query.Text.ReplaceLineEndings("\n").Contains(text, StringComparison.Ordinal));

    /// <summary>The parts of the plans of the last <see cref="OfAsync" /> that go through every row of <paramref name="table" />, though PostgreSQL is told to avoid it.</summary>
    public async Task<IReadOnlyList<string>> WholeReadsAsync(string connectionString, string table)
    {
        NpgsqlConnectionStringBuilder builder = new(connectionString) { Pooling = false, Options = INDEXED_OPTIONS };
        await using NpgsqlConnection connection = new(builder.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        List<string> found = new();
        foreach (SentQuery query in _sent.Where(query => query.Text.Contains($" {table} AS ", StringComparison.Ordinal)))
        {
            await using NpgsqlCommand explain = new($"EXPLAIN (FORMAT JSON) {query.Text}", connection);
            explain.Parameters.AddRange(query.Parameters.Select(parameter => parameter.Clone()).ToArray());
            using JsonDocument plan = JsonDocument.Parse((string)(await explain.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
            found.AddRange(NodesOf(plan.RootElement[0].GetProperty("Plan")).Where(node => IsWholeRead(node, table)).Select(node => node.GetRawText()));
        }

        return found;
    }

    /// <summary>The queries of the last <see cref="OfAsync" /> that ask whether an id is among those of many tasks, as a value or beside another condition.</summary>
    public IReadOnlyList<string> AskingAmongTasks() => _sent.Select(query => query.Text).Where(query => AmongTasks().IsMatch(query)).ToList();

    /// <summary>How many queries of the last <see cref="OfAsync" /> hold a match of <paramref name="pattern" />.</summary>
    public int OfPattern(Regex pattern) => _sent.Count(query => pattern.IsMatch(query.Text));

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (eventData.CommandSource != CommandSource.SaveChanges)
            _sent.Enqueue(new SentQuery(command.CommandText, command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone()).ToArray()));

        return ValueTask.FromResult(result);
    }

    [GeneratedRegex(@"(,|\bSELECT|\bOR) \w+\.\w+ IN \(\s*SELECT \w+\.id\s+FROM tasks AS ")]
    private static partial Regex AmongTasks();

    private void CountOn(IWebHostBuilder builder)
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(this)));
    }

    private static IEnumerable<JsonElement> NodesOf(JsonElement node) =>
        node.TryGetProperty("Plans", out JsonElement below) ? below.EnumerateArray().SelectMany(NodesOf).Prepend(node) : [node];

    private static bool IsWholeRead(JsonElement node, string table) =>
        node.TryGetProperty("Relation Name", out JsonElement name) && name.GetString() == table && !node.TryGetProperty("Index Cond", out _) && !node.TryGetProperty("Recheck Cond", out _);

    /// <summary>A query as it was sent.</summary>
    private sealed record SentQuery(string Text, NpgsqlParameter[] Parameters);
}
