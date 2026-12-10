using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserKeyboard" /> over a <c>keydown</c> listener from <c>js/keyboard.js</c>.</summary>
internal sealed class BrowserKeyboard(IJSRuntime js) : IBrowserKeyboard
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/keyboard.js";
    private const string PREVENT_KEY_DEFAULTS = "preventKeyDefaults";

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

    /// <summary>A <c>keydown</c> listener that disposing removes.</summary>
    private sealed class KeyDefaultsListener(IJSObjectReference listener) : IAsyncDisposable
    {
        private const string REMOVE = "remove";

        public async ValueTask DisposeAsync()
        {
            try
            {
                await listener.InvokeVoidAsync(REMOVE);
                await listener.DisposeAsync();
            }
            catch (JSException)
            {
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }

    /// <summary>The handle returned when the browser could not add a listener.</summary>
    private sealed class NoListener : IAsyncDisposable
    {
        public static readonly NoListener INSTANCE = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
