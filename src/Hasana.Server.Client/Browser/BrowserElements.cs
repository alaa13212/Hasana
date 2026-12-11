using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserElements" /> over <c>js/elements.js</c>.</summary>
internal sealed class BrowserElements(IJSRuntime js) : IBrowserElements
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/elements.js";
    private const string SELECT_TEXT = "selectText";

    public async Task SelectTextAsync(string elementId)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(SELECT_TEXT, elementId);
        }
        catch (JSException)
        {
        }
    }
}
