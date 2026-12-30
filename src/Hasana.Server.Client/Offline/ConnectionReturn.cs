using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Offline;

/// <summary>
///     Runs <paramref name="forget" /> through <paramref name="invoke" /> once a refusal for having no connection is out of date: when the connection is back, or after
///     <see cref="TIME_TO_READ" /> when it is there all along. Not when something else was refused since.
/// </summary>
public sealed class ConnectionReturn(IConnection connection, TimeProvider clock, Func<Func<Task>, Task> invoke, Func<Task> forget) : IDisposable
{
    /// <summary>How long a refusal for having no connection shows while there is one.</summary>
    public static readonly TimeSpan TIME_TO_READ = TimeSpan.FromSeconds(10);

    /// <summary>The refusal for having no connection that was shown last; null when another took its place or it was forgotten.</summary>
    private RefusedException? _awaited;

    private ITimer? _reading;
    private bool _isDisposed;

    public void Dispose()
    {
        _isDisposed = true;
        Stop();
    }

    /// <summary>Takes note of what was <paramref name="refused" /> last, and awaits the connection when that is for having none.</summary>
    public void AwaitAfter(RefusedException refused)
    {
        Stop();
        if (_isDisposed || refused.Reason != Refusal.NoConnection)
            return;

        _awaited = refused;
        connection.Changed += ForgetOnReturn;
        if (!connection.IsOffline)
            _reading = clock.CreateTimer(_ => ForgetUnlessOffline(), null, TIME_TO_READ, Timeout.InfiniteTimeSpan);
    }

    private void Stop()
    {
        _awaited = null;
        connection.Changed -= ForgetOnReturn;
        _reading?.Dispose();
        _reading = null;
    }

    private void ForgetOnReturn(object? sender, EventArgs args) => ForgetUnlessOffline();

    private void ForgetUnlessOffline()
    {
        if (!connection.IsOffline && _awaited is { } refused)
            _ = invoke(() => ForgetAsync(refused));
    }

    /// <summary>Forgets <paramref name="refused" /> unless something else was refused since.</summary>
    private Task ForgetAsync(RefusedException refused)
    {
        if (_awaited != refused)
            return Task.CompletedTask;

        Stop();
        return forget();
    }
}
