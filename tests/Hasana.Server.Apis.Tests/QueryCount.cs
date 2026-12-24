using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>Counts the queries a server sends its database, leaving out its writes.</summary>
internal sealed class QueryCount : DbCommandInterceptor
{
    private int _count;

    /// <summary>How many queries <paramref name="call" /> sends.</summary>
    public async Task<int> OfAsync(Func<Task> call)
    {
        Interlocked.Exchange(ref _count, 0);
        await call();
        return Volatile.Read(ref _count);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (eventData.CommandSource != CommandSource.SaveChanges)
            Interlocked.Increment(ref _count);

        return ValueTask.FromResult(result);
    }
}
