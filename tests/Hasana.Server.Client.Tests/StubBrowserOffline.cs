using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserOffline" /> that notes what is turned off and hands over its listener.</summary>
internal sealed class StubBrowserOffline : IBrowserOffline
{
    /// <summary>What the page listens with; null before it does.</summary>
    public OfflineListener? Listener { get; private set; }

    /// <summary>Why what needs a connection is off; null while it is on.</summary>
    public string? Reason { get; private set; }

    /// <summary>Whether the page is in a tab behind another one.</summary>
    public bool IsHidden { get; set; }

    public Task<IAsyncDisposable> WatchAsync(OfflineListener listener)
    {
        Listener = listener;
        return Task.FromResult<IAsyncDisposable>(new Watch());
    }

    public Task TurnAsync(string? reason)
    {
        Reason = reason;
        return Task.CompletedTask;
    }

    public Task<bool> IsHiddenAsync() => Task.FromResult(IsHidden);

    private sealed class Watch : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
