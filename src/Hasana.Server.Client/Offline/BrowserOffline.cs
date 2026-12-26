using Hasana.Server.Client.Browser;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Offline;

/// <summary><see cref="IBrowserOffline" /> over <c>js/offline.js</c> and <c>service-worker.js</c>.</summary>
internal sealed class BrowserOffline(IJSRuntime js) : IBrowserOffline
{
    private const string MODULE = "./js/offline.js";
    private const string WATCH = "watch";
    private const string TURN = "turn";
    private const string IS_HIDDEN = "isHidden";

    private readonly ScriptModule _module = new(js, MODULE);

    public async Task<IAsyncDisposable> WatchAsync(OfflineListener listener)
    {
        DotNetObjectReference<OfflineReceiver> receiver = DotNetObjectReference.Create(new OfflineReceiver(listener));
        return new ScriptWatch(await _module.TryCallAsync<IJSObjectReference>(WATCH, receiver), receiver);
    }

    public Task TurnAsync(string? reason) => _module.TryCallAsync<object>(TURN, reason);

    public Task<bool> IsHiddenAsync() => _module.TryCallAsync<bool>(IS_HIDDEN);
}
