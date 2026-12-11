using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IChangeFeed" /> that records what a screen watches and lets the test say that an item changed.</summary>
internal sealed class StubChangeFeed : IChangeFeed
{
    private readonly List<(ChangedItem Item, Func<Task> Callback)> _watches = new();

    /// <summary>The items being watched now.</summary>
    public IEnumerable<ChangedItem> Watching => _watches.Select(watch => watch.Item);

    public Task<IAsyncDisposable> WatchAsync(ChangedItem item, Func<Task> onChanged)
    {
        (ChangedItem, Func<Task>) watch = (item, onChanged);
        _watches.Add(watch);
        return Task.FromResult<IAsyncDisposable>(new Stop(() => _watches.Remove(watch)));
    }

    /// <summary>Runs the callbacks of everyone watching <paramref name="item" />, as a live update would.</summary>
    public async Task RaiseAsync(ChangedItem item)
    {
        foreach ((ChangedItem Item, Func<Task> Callback) watch in _watches.Where(watch => watch.Item == item).ToList())
            await watch.Callback();
    }

    private sealed class Stop(Action stop) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            stop();
            return ValueTask.CompletedTask;
        }
    }
}
