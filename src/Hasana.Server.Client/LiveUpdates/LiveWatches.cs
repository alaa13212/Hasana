using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The watches a component starts before its first read and holds until it is disposed.</summary>
internal sealed class LiveWatches(IChangeFeed feed) : IAsyncDisposable
{
    private readonly List<Task<IAsyncDisposable>> _watches = new();
    private bool _isDisposed;

    /// <summary>Runs <paramref name="onChanged" /> whenever <paramref name="item" /> changes, until disposed; returns when the component may read what it shows.</summary>
    public async Task AddAsync(LiveItem item, EventCallback onChanged)
    {
        StartedWatch started = feed.Start(new ReadItem(item, null), onChanged.InvokeAsync);
        if (_isDisposed)
            _ = StopAsync(started.Watch);
        else
            _watches.Add(started.Watch);

        await started.Ready;
    }

    /// <summary>Ends the watches, one that has not begun as soon as it does.</summary>
    public ValueTask DisposeAsync()
    {
        _isDisposed = true;
        foreach (Task<IAsyncDisposable> watch in _watches)
            _ = StopAsync(watch);

        _watches.Clear();
        return ValueTask.CompletedTask;
    }

    private static async Task StopAsync(Task<IAsyncDisposable> watch) => await (await watch).DisposeAsync();
}
