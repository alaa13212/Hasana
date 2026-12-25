using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserClipboard" /> over <c>navigator.clipboard</c> and <c>js/clipboard.js</c>.</summary>
internal sealed class BrowserClipboard(IJSRuntime js) : IBrowserClipboard
{
    private const string WRITE_TEXT = "navigator.clipboard.writeText";
    private const string IMPORT = "import";
    private const string MODULE = "./js/clipboard.js";
    private const string COPY_LINKS = "copyLinks";
    private const string WATCH_LINES = "watchLines";

    public async Task<bool> CopyAsync(string text)
    {
        try
        {
            await js.InvokeVoidAsync(WRITE_TEXT, text);
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task<bool> CopyLinksAsync(IReadOnlyList<CopiedLink> links)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(COPY_LINKS, links);
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task<IAsyncDisposable> WatchLinesAsync(string elementId, Func<string, Task> pasted)
    {
        DotNetObjectReference<PastedLinesListener> listener = DotNetObjectReference.Create(new PastedLinesListener(pasted));
        return new ScriptWatch(await new ScriptModule(js, MODULE).TryCallAsync<IJSObjectReference>(WATCH_LINES, elementId, listener), listener);
    }
}
