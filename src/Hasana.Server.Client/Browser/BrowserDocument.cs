using Hasana.Domain.Localisation;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserDocument" /> over <c>document.documentElement</c> and <c>js/page.js</c>.</summary>
internal sealed class BrowserDocument(IJSRuntime js) : IBrowserDocument
{
    private const string SET_ROOT_ATTRIBUTE = "document.documentElement.setAttribute";
    private const string LANG = "lang";
    private const string DIR = "dir";
    private const string IMPORT = "import";
    private const string MODULE = "./js/page.js";
    private const string WATCH_HIDDEN = "watchHidden";
    private const string IS_NARROW = "isNarrow";

    public async Task SetLanguageAsync(Language language)
    {
        try
        {
            await js.InvokeVoidAsync(SET_ROOT_ATTRIBUTE, LANG, language.Code);
            await js.InvokeVoidAsync(SET_ROOT_ATTRIBUTE, DIR, language.HtmlDirection);
        }
        catch (JSException)
        {
        }
    }

    public async Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden)
    {
        DotNetObjectReference<HiddenListener> listener = DotNetObjectReference.Create(new HiddenListener(hidden));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new Watch(await module.InvokeAsync<IJSObjectReference?>(WATCH_HIDDEN, listener), listener);
        }
        catch (JSException)
        {
            return new Watch(null, listener);
        }
    }

    public async Task<bool> IsNarrowAsync()
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return await module.InvokeAsync<bool>(IS_NARROW);
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>The listeners that disposing removes.</summary>
    private sealed class Watch(IJSObjectReference? added, IDisposable listener) : IAsyncDisposable
    {
        private const string REMOVE = "remove";

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (added is not null)
                {
                    await added.InvokeVoidAsync(REMOVE);
                    await added.DisposeAsync();
                }
            }
            catch (JSException)
            {
            }
            catch (JSDisconnectedException)
            {
            }
            finally
            {
                listener.Dispose();
            }
        }
    }
}
