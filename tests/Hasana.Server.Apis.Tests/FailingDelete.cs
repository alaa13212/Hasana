using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Fails the first delete from <paramref name="table" />.</summary>
internal sealed class FailingDelete(string table) : DbCommandInterceptor
{
    private int _count;

    /// <summary>Whether a delete was failed.</summary>
    public bool HasFailed => _count > 0;

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        command.CommandText.Contains($"DELETE FROM {table}", StringComparison.Ordinal) && Interlocked.Increment(ref _count) == 1
            ? throw new NpgsqlException("The test fails this delete")
            : ValueTask.FromResult(result);
}
