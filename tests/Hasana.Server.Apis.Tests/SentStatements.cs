using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>Notes the text of every statement a server sends its database, reads and writes alike.</summary>
internal sealed class SentStatements : DbCommandInterceptor
{
    private readonly ConcurrentQueue<string> _sent = new();

    /// <summary>The statements <paramref name="call" /> sends, in order.</summary>
    public async Task<IReadOnlyList<string>> OfAsync(Func<Task> call)
    {
        _sent.Clear();
        await call();
        return _sent.ToList();
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(command.CommandText);
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(command.CommandText);
        return ValueTask.FromResult(result);
    }
}
