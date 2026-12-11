using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The live updates this browser receives, as the changes other people make to items it shows.</summary>
public interface IChangeFeed
{
    /// <summary>
    ///     Runs <paramref name="onChanged" /> each time <paramref name="item" /> changes, and once more whenever the connection returns
    ///     after a break; the caller refetches the item through the API. Dispose the answer to stop.
    /// </summary>
    Task<IAsyncDisposable> WatchAsync(ChangedItem item, Func<Task> onChanged);
}
