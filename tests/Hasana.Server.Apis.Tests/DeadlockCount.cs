using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Counts the commands PostgreSQL broke off to end a deadlock, those of changes made again included.</summary>
internal sealed class DeadlockCount : DbCommandInterceptor
{
    private int _count;

    public int Count => _count;

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Exception is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected })
            Interlocked.Increment(ref _count);

        return Task.CompletedTask;
    }
}
