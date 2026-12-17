using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Server.Apis.Tests;

/// <summary>Makes a query that was told to stop take a moment to do so, and records that it has.</summary>
internal sealed class LingeringQueryStop : DbCommandInterceptor
{
    private static readonly TimeSpan LINGER = TimeSpan.FromMilliseconds(500);

    public bool HasStopped { get; private set; }

    public override Task CommandCanceledAsync(DbCommand command, CommandEndEventData eventData, CancellationToken cancellationToken = default) => StopAsync();

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default) => StopAsync();

    private async Task StopAsync()
    {
        await Task.Delay(LINGER, TimeProvider.System, CancellationToken.None);
        HasStopped = true;
    }
}
