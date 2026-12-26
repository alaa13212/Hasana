using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The live updates this browser receives when items it shows change.</summary>
public interface IChangeFeed
{
    /// <summary>Runs before the watchers of an item that changed, and when the connection returned after a break.</summary>
    event EventHandler? Heard;

    /// <summary>
    ///     Runs <paramref name="onChanged" /> each time <paramref name="item" /> changes, and once more whenever the connection returns
    ///     after a break. Dispose the answer to stop.
    /// </summary>
    Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged);

    /// <summary>
    ///     As <see cref="WatchAsync" />, for a component that reads what it shows: runs <paramref name="onChanged" /> as well when the
    ///     item may have changed between that read and the watch.
    /// </summary>
    StartedWatch Start(ReadItem read, Func<Task> onChanged);
}
