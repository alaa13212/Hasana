using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IChangeFeed" /> that records what a screen watches and lets the test say that an item changed.</summary>
internal sealed class StubChangeFeed : IChangeFeed
{
    public event EventHandler? Heard;

    private readonly List<(LiveItem Item, Func<Task> Callback)> _watches = new();

    /// <summary>The items being watched now.</summary>
    public IEnumerable<LiveItem> Watching => _watches.Select(watch => watch.Item);

    /// <summary>The items that components asked to watch, with when they were read, in the order asked.</summary>
    public List<ReadItem> Reads { get; } = new();

    /// <summary>While set, a watch starts only once this completes.</summary>
    public TaskCompletionSource? Held { get; set; }

    /// <summary>Whether components may read before their watch starts, as while there is no live connection.</summary>
    public bool IsReadyAtOnce { get; set; }

    public async Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged)
    {
        if (Held is { } held)
            await held.Task;

        (LiveItem, Func<Task>) watch = (item, onChanged);
        _watches.Add(watch);
        return new StopWatching(() => _watches.Remove(watch));
    }

    public StartedWatch Start(ReadItem read, Func<Task> onChanged)
    {
        Reads.Add(read);
        Task<IAsyncDisposable> watch = WatchAsync(read.Item, onChanged);
        return new StartedWatch(watch, IsReadyAtOnce ? Task.CompletedTask : watch);
    }

    /// <summary>Runs the callbacks of everyone watching <paramref name="item" />, as a live update would.</summary>
    public async Task RaiseAsync(LiveItem item)
    {
        Heard?.Invoke(this, EventArgs.Empty);
        foreach ((LiveItem Item, Func<Task> Callback) watch in _watches.Where(watch => watch.Item == item).ToList())
            await watch.Callback();
    }
}
