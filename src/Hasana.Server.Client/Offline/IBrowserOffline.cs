namespace Hasana.Server.Client.Offline;

/// <summary>What the browser does for a page without a connection.</summary>
public interface IBrowserOffline
{
    /// <summary>Has the browser store the app on this device and tell <paramref name="listener" /> what happens, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchAsync(OfflineListener listener);

    /// <summary>Turns off everything on the page that needs a connection, for <paramref name="reason" />; null turns it on again.</summary>
    Task TurnAsync(string? reason);

    /// <summary>Whether nobody can see the page, as in a tab behind another one.</summary>
    Task<bool> IsHiddenAsync();
}
