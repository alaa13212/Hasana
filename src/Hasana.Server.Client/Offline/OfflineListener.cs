namespace Hasana.Server.Client.Offline;

/// <summary>What a page runs when the browser tells it something.</summary>
public sealed class OfflineListener
{
    /// <summary>Runs when the browser's network comes or goes.</summary>
    public required Func<Task> NetworkChanged { get; init; }

    /// <summary>Runs when the person tries something that is off without a connection.</summary>
    public required Func<Task> Blocked { get; init; }

    /// <summary>Runs when a hidden page is seen again.</summary>
    public required Func<Task> Seen { get; init; }

    /// <summary>Runs when a newer version of Hasana than the page's own is on this device.</summary>
    public required Func<Task> VersionReady { get; init; }
}
