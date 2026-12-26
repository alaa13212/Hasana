using Microsoft.JSInterop;

namespace Hasana.Server.Client.Offline;

/// <summary>What <c>js/offline.js</c> calls.</summary>
internal sealed class OfflineReceiver(OfflineListener listener)
{
    [JSInvokable]
    public Task NetworkChangedAsync() => listener.NetworkChanged();

    [JSInvokable]
    public Task BlockedAsync() => listener.Blocked();

    [JSInvokable]
    public Task SeenAsync() => listener.Seen();

    [JSInvokable]
    public Task VersionReadyAsync() => listener.VersionReady();
}
