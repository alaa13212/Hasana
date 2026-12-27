using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>Leaves queries unanswered while the database is silent, and makes one that was told to stop take a moment to do so.</summary>
internal sealed class LingeringQueryStop : DbCommandInterceptor
{
    private static readonly TimeSpan LINGER = TimeSpan.FromMilliseconds(500);

    /// <summary>Whether the database leaves each query unanswered.</summary>
    public bool IsSilent { get; set; }

    public bool HasStopped { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (IsSilent)
            command.CommandText = $"SELECT pg_sleep(600); {command.CommandText}";

        return ValueTask.FromResult(result);
    }

    public override Task CommandCanceledAsync(DbCommand command, CommandEndEventData eventData, CancellationToken cancellationToken = default) => StopAsync();

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default) => StopAsync();

    private async Task StopAsync()
    {
        await Task.Delay(LINGER, TimeProvider.System, CancellationToken.None);
        HasStopped = true;
    }
}
