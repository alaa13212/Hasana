using Hasana.Domain.Localisation;
using Hasana.Server.Client.Extensions;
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
    private const string WATCH_PHONE = "watchPhone";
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

    public Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden) => WatchAsync(WATCH_HIDDEN, new HiddenListener(hidden));

    public Task<IAsyncDisposable> WatchPhoneAsync(Func<bool, Task> changed) => WatchAsync(WATCH_PHONE, new PhoneListener(changed));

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

    /// <summary>Has the module's function <paramref name="watch" /> call <paramref name="listener" /> until the returned handle is disposed.</summary>
    private async Task<IAsyncDisposable> WatchAsync<TListener>(string watch, TListener listener) where TListener : class
    {
        DotNetObjectReference<TListener> reference = DotNetObjectReference.Create(listener);
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new Watch(await module.InvokeAsync<IJSObjectReference?>(watch, reference), reference);
        }
        catch (JSException)
        {
            return new Watch(null, reference);
        }
    }

    /// <summary>The listeners that disposing removes.</summary>
    private sealed class Watch(IJSObjectReference? added, IDisposable listener) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (added is not null)
                    await added.RemoveAsync();
            }
            finally
            {
                listener.Dispose();
            }
        }
    }
}
