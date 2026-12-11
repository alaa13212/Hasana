using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The live updates this browser receives, as the changes other people make to items it shows.</summary>
public interface IChangeFeed
{
    /// <summary>
    ///     Runs <paramref name="onChanged" /> each time <paramref name="item" /> changes, and once more whenever the connection returns
    ///     after a break. Dispose the answer to stop.
    /// </summary>
    Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged);
}
