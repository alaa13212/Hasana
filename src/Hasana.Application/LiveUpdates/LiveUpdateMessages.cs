namespace Hasana.Application.LiveUpdates;

/// <summary>Where the live updates hub lives and the names of the messages it sends and takes.</summary>
public static class LiveUpdateMessages
{
    /// <summary>The path of the hub, which a signed-in browser connects to.</summary>
    public const string PATH = "/api/v1/live";

    /// <summary>The message a client sends to start receiving updates about an item.</summary>
    public const string WATCH = "Watch";

    /// <summary>The message a client sends to stop receiving updates about an item.</summary>
    public const string UNWATCH = "Unwatch";

    /// <summary>The message the hub sends with a <see cref="ChangedItem" /> when an item changed.</summary>
    public const string CHANGED = "Changed";
}
