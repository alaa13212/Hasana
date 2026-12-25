namespace Hasana.Server.Client.Offline;

/// <param name="NetworkChanged">Runs when the browser's network comes or goes.</param>
/// <param name="Blocked">Runs when the person tries something that is off without a connection.</param>
/// <param name="VersionReady">Runs when a newer version of Hasana than the page's own is on this device.</param>
public sealed record OfflineListener(Func<Task> NetworkChanged, Func<Task> Blocked, Func<Task> VersionReady);
