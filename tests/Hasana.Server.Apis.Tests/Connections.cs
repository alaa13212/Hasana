using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Notes the database connections open for <paramref name="test" />, or for the calling test when it is null.</summary>
internal sealed class Connections(CallingTest? test) : DbConnectionInterceptor
{
    private CallingTest? Test => test ?? CallingTest.Current;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Add(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Add(connection);
        return Task.CompletedTask;
    }

    public override InterceptionResult ConnectionClosing(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Remove(connection);
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Remove(connection);
        return ValueTask.FromResult(result);
    }

    private void Add(DbConnection connection)
    {
        if (Test is { } owner)
            owner.Connections[((NpgsqlConnection)connection).ProcessID] = true;
    }

    private void Remove(DbConnection connection) => Test?.Connections.TryRemove(((NpgsqlConnection)connection).ProcessID, out _);
}
