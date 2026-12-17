using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The watches a component starts before its first read and holds until it is disposed.</summary>
internal sealed class LiveWatches(IChangeFeed feed) : IAsyncDisposable
{
    private readonly List<IAsyncDisposable> _watches = new();
    private bool _isDisposed;

    /// <summary>Runs <paramref name="onChanged" /> whenever <paramref name="item" /> changes, from the time this returns.</summary>
    public async Task AddAsync(LiveItem item, EventCallback onChanged)
    {
        IAsyncDisposable watch = await feed.WatchAsync(item, onChanged.InvokeAsync);
        if (_isDisposed)
            await watch.DisposeAsync();
        else
            _watches.Add(watch);
    }

    public async ValueTask DisposeAsync()
    {
        _isDisposed = true;
        foreach (IAsyncDisposable watch in _watches)
            await watch.DisposeAsync();

        _watches.Clear();
    }
}
