using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Offline;

/// <summary>Runs <paramref name="forget" /> once the connection is back that something was refused for the lack of.</summary>
internal sealed class ConnectionReturn(IConnection connection, Func<Task> forget) : IDisposable
{
    public void Dispose() => connection.Changed -= ForgetOnReturn;

    /// <summary>Awaits the connection when <paramref name="refused" /> is for having none.</summary>
    public void AwaitAfter(RefusedException refused)
    {
        connection.Changed -= ForgetOnReturn;
        if (refused.Reason == Refusal.NoConnection)
            connection.Changed += ForgetOnReturn;
    }

    private void ForgetOnReturn(object? sender, EventArgs args)
    {
        if (connection.IsOffline)
            return;

        connection.Changed -= ForgetOnReturn;
        _ = forget();
    }
}
