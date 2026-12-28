namespace Hasana.Application.LiveUpdates;

/// <summary>Where the live updates hub lives and the names of the messages it sends and takes.</summary>
public static class LiveUpdateMessages
{
    /// <summary>The path of the hub, which a signed-in browser connects to.</summary>
    public const string PATH = "/live";

    /// <summary>The message a client sends to start receiving updates about an item.</summary>
    public const string WATCH = "Watch";

    /// <summary>As <see cref="WATCH" />, with how long ago the client began to read what it shows of the item, answered with whether it may have changed since.</summary>
    public const string WATCH_READ = "WatchRead";

    /// <summary>The message a client sends to stop receiving updates about an item.</summary>
    public const string UNWATCH = "Unwatch";

    /// <summary>The message a client sends to start receiving updates about each item of a <see cref="WatchList" />, answered with a <see cref="WatchAnswer" />.</summary>
    public const string WATCH_ALL = "WatchAll";

    /// <summary>The message a client sends to stop receiving updates about each of a list of items.</summary>
    public const string UNWATCH_ALL = "UnwatchAll";

    /// <summary>The most items that one <see cref="WATCH_ALL" /> or <see cref="UNWATCH_ALL" /> names.</summary>
    public const int MAX_ITEMS = 500;

    /// <summary>The most items that one connection watches at once.</summary>
    public const int MAX_WATCHED = 10_000;

    /// <summary>The message the hub sends with a <see cref="LiveItem" /> when an item changed.</summary>
    public const string CHANGED = "Changed";
}
