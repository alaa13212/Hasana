using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The watches a component starts before its first read and holds until it is disposed.</summary>
internal sealed class LiveWatches(IChangeFeed feed) : IAsyncDisposable
{
    private readonly List<Task<IAsyncDisposable>> _watches = new();
    private bool _isDisposed;

    /// <summary>Runs <paramref name="onChanged" /> whenever <paramref name="item" /> changes, until disposed; returns when the component may read what it shows.</summary>
    public Task AddAsync(LiveItem item, EventCallback onChanged) => AddAsync(new ReadItem(item, null), onChanged);

    /// <summary>As the other, for an item that is being read already: runs <paramref name="onChanged" /> as well when it may have changed between that read and the watch.</summary>
    public async Task AddAsync(ReadItem read, EventCallback onChanged)
    {
        StartedWatch started = feed.Start(read, onChanged.InvokeAsync);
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
