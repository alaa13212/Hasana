using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserKeyboard" /> over a <c>keydown</c> listener from <c>js/keyboard.js</c>.</summary>
internal sealed class BrowserKeyboard(IJSRuntime js) : IBrowserKeyboard
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/keyboard.js";
    private const string PREVENT_KEY_DEFAULTS = "preventKeyDefaults";

    public async Task PreventDefaultsAsync(ElementReference element, IReadOnlyCollection<string> keys)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(PREVENT_KEY_DEFAULTS, element, keys);
        }
        catch (JSException)
        {
        }
    }
}
