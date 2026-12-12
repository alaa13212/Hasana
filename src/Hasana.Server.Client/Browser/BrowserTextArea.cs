using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserTextArea" /> over <c>js/textarea.js</c>.</summary>
internal sealed class BrowserTextArea(IJSRuntime js) : IBrowserTextArea
{
    private const string FORMAT = "format";
    private const string IMPORT = "import";
    private const string INSERT = "insert";
    private const string WATCH_PASTED_IMAGES = "watchPastedImages";
    private const string MODULE = "./js/textarea.js";

    public async Task<string?> FormatAsync(ElementReference textArea, EditorFormat format)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return await module.InvokeAsync<string>(FORMAT, textArea, JsonNamingPolicy.CamelCase.ConvertName(format.ToString()));
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<string?> InsertAsync(ElementReference textArea, string text)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return await module.InvokeAsync<string>(INSERT, textArea, text);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<IDisposable> WatchPastedImagesAsync(ElementReference textArea, Func<Task> pasted)
    {
        DotNetObjectReference<PasteListener> listener = DotNetObjectReference.Create(new PasteListener(pasted));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(WATCH_PASTED_IMAGES, textArea, listener);
        }
        catch (JSException)
        {
        }

        return listener;
    }
}
