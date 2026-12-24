using Hasana.Application.Push;
using Hasana.Domain.Extensions;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserPush" /> over <c>js/push.js</c> and <c>service-worker.js</c>.</summary>
internal sealed class BrowserPush(IJSRuntime js) : IBrowserPush
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/push.js";
    private const string READ_ABILITY = "readAbility";
    private const string ASK = "ask";
    private const string REGISTER = "register";
    private const string FIND = "find";
    private const string END = "end";
    private const string WATCH_OPENED = "watchOpened";

    public async Task<PushAbility> ReadAbilityAsync() => EnumParser.ReadDefined<PushAbility>(await TryCallAsync<string>(READ_ABILITY)) ?? PushAbility.Unsupported;

    public Task<PushDeviceForm?> AskAsync(string publicKey) => TryCallAsync<PushDeviceForm>(ASK, publicKey);

    public Task<PushDeviceForm?> RegisterAsync(string publicKey) => TryCallAsync<PushDeviceForm>(REGISTER, publicKey);

    public Task<PushDeviceForm?> FindAsync() => TryCallAsync<PushDeviceForm>(FIND);

    public Task EndAsync() => TryCallAsync<object>(END);

    public async Task<IAsyncDisposable> WatchOpenedAsync(Func<string, Task> open)
    {
        DotNetObjectReference<OpenedMessageListener> listener = DotNetObjectReference.Create(new OpenedMessageListener(open));
        return new ScriptWatch(await TryCallAsync<IJSObjectReference>(WATCH_OPENED, listener), listener);
    }

    /// <summary>What <paramref name="function" /> of the module answers; the default when the browser fails it.</summary>
    private async Task<T?> TryCallAsync<T>(string function, params object?[] arguments)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return await module.InvokeAsync<T?>(function, arguments);
        }
        catch (JSException)
        {
            return default;
        }
    }
}
