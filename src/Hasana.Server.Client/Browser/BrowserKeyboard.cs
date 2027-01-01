using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserKeyboard" /> over <c>keydown</c> listeners from <c>js/keyboard.js</c>.</summary>
internal sealed class BrowserKeyboard(IJSRuntime js) : IBrowserKeyboard
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/keyboard.js";
    private const string PREVENT_KEY_DEFAULTS = "preventKeyDefaults";
    private const string WATCH_EDGE = "watchEdge";

    public async Task<IAsyncDisposable> PreventDefaultsAsync(ElementReference element, IReadOnlyCollection<string> keys)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new KeyDefaultsListener(await module.InvokeAsync<IJSObjectReference>(PREVENT_KEY_DEFAULTS, element, keys));
        }
        catch (JSException)
        {
            return NoListener.INSTANCE;
        }
    }

    public async Task<IAsyncDisposable> WatchEdgeAsync(ElementReference element, Func<Task> left)
    {
        DotNetObjectReference<EdgeListener> listener = DotNetObjectReference.Create(new EdgeListener(left));
        return new ScriptWatch(await new ScriptModule(js, MODULE).TryCallAsync<IJSObjectReference>(WATCH_EDGE, element, KeyNames.Backward, listener), listener);
    }

    /// <summary>A <c>keydown</c> listener that disposing removes.</summary>
    private sealed class KeyDefaultsListener(IJSObjectReference listener) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => listener.RemoveAsync();
    }

    /// <summary>The handle returned when the browser could not add a listener.</summary>
    private sealed class NoListener : IAsyncDisposable
    {
        public static readonly NoListener INSTANCE = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
