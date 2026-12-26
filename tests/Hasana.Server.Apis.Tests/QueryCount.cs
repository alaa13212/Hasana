using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Counts the queries a server sends its database, leaving out its writes.</summary>
internal sealed partial class QueryCount : DbCommandInterceptor
{
    private readonly ConcurrentQueue<string> _sent = new();

    /// <summary>Starts a workspace whose server has its queries counted, without background jobs that would add their own.</summary>
    public Task<TestWorkspace> StartWorkspaceAsync(PostgresContainer postgres) => TestWorkspace.StartAsync(postgres, builder =>
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(this)));
    });

    /// <summary>How many queries <paramref name="call" /> sends.</summary>
    public async Task<int> OfAsync(Func<Task> call)
    {
        _sent.Clear();
        await call();
        return _sent.Count;
    }

    /// <summary>How many queries of the last <see cref="OfAsync" /> read <paramref name="table" />.</summary>
    public int OfTable(string table) => _sent.Count(query => query.Contains($"FROM {table} AS ", StringComparison.Ordinal));

    /// <summary>How many queries of the last <see cref="OfAsync" /> hold <paramref name="text" />.</summary>
    public int OfText(string text) => _sent.Count(query => query.ReplaceLineEndings("\n").Contains(text, StringComparison.Ordinal));

    /// <summary>The queries of the last <see cref="OfAsync" /> that ask whether an id is among those of many tasks, as a value or beside another condition.</summary>
    public IReadOnlyList<string> AskingAmongTasks() => _sent.Where(query => AmongTasks().IsMatch(query)).ToList();

    /// <summary>How many queries of the last <see cref="OfAsync" /> hold a match of <paramref name="pattern" />.</summary>
    public int OfPattern(Regex pattern) => _sent.Count(pattern.IsMatch);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (eventData.CommandSource != CommandSource.SaveChanges)
            _sent.Enqueue(command.CommandText);

        return ValueTask.FromResult(result);
    }

    [GeneratedRegex(@"(,|\bSELECT|\bOR) \w+\.\w+ IN \(\s*SELECT \w+\.id\s+FROM tasks AS ")]
    private static partial Regex AmongTasks();
}
