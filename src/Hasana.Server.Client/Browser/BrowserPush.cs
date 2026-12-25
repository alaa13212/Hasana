using Hasana.Application.Push;
using Hasana.Domain.Extensions;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserPush" /> over <c>js/push.js</c> and <c>service-worker.js</c>.</summary>
internal sealed class BrowserPush(IJSRuntime js) : IBrowserPush
{
    private const string MODULE = "./js/push.js";
    private const string READ_ABILITY = "readAbility";
    private const string ASK = "ask";
    private const string REGISTER = "register";
    private const string FIND = "find";
    private const string END = "end";
    private const string WATCH_OPENED = "watchOpened";

    private readonly ScriptModule _module = new(js, MODULE);

    public async Task<PushAbility> ReadAbilityAsync() => EnumParser.ReadDefined<PushAbility>(await _module.TryCallAsync<string>(READ_ABILITY)) ?? PushAbility.Unsupported;

    public Task<PushDeviceForm?> AskAsync(string publicKey) => _module.TryCallAsync<PushDeviceForm>(ASK, publicKey);

    public Task<PushDeviceForm?> RegisterAsync(string publicKey) => _module.TryCallAsync<PushDeviceForm>(REGISTER, publicKey);

    public Task<PushDeviceForm?> FindAsync() => _module.TryCallAsync<PushDeviceForm>(FIND);

    public Task EndAsync() => _module.TryCallAsync<object>(END);

    public async Task<IAsyncDisposable> WatchOpenedAsync(Func<string, Task> open)
    {
        DotNetObjectReference<OpenedMessageListener> listener = DotNetObjectReference.Create(new OpenedMessageListener(open));
        return new ScriptWatch(await _module.TryCallAsync<IJSObjectReference>(WATCH_OPENED, listener), listener);
    }
}
