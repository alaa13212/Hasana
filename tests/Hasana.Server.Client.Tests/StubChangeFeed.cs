using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IChangeFeed" /> that records what a screen watches and lets the test say that an item changed.</summary>
internal sealed class StubChangeFeed : IChangeFeed
{
    private readonly List<(LiveItem Item, Func<Task> Callback)> _watches = new();

    /// <summary>The items being watched now.</summary>
    public IEnumerable<LiveItem> Watching => _watches.Select(watch => watch.Item);

    /// <summary>While set, a watch starts only once this completes.</summary>
    public TaskCompletionSource? Held { get; set; }

    public async Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged)
    {
        if (Held is { } held)
            await held.Task;

        (LiveItem, Func<Task>) watch = (item, onChanged);
        _watches.Add(watch);
        return new Stop(() => _watches.Remove(watch));
    }

    /// <summary>Runs the callbacks of everyone watching <paramref name="item" />, as a live update would.</summary>
    public async Task RaiseAsync(LiveItem item)
    {
        foreach ((LiveItem Item, Func<Task> Callback) watch in _watches.Where(watch => watch.Item == item).ToList())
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
