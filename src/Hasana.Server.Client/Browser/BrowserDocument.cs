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
    private const string IS_HIDDEN = "isHidden";
    private const string WATCH_HIDDEN = "watchHidden";
    private const string WATCH_LEFT = "watchLeft";
    private const string WATCH_SHOWN = "watchShown";
    private const string WATCH_PHONE = "watchPhone";
    private const string WHEN_DRAWN = "whenDrawn";
    private const string WATCH_PRESSED_LINKS = "watchPressedLinks";
    private const string WATCH_NEARED = "watchNeared";
    private const string IS_NARROW = "isNarrow";
    private const string GO_BACK = "goBack";
    private const string GO_BACK_TO = "goBackTo";
    private const string GO_TO_PLACE = "goToPlace";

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

    public Task<bool> IsHiddenAsync() => AskAsync(IS_HIDDEN);

    public Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden) => WatchAsync(WATCH_HIDDEN, new HiddenListener(hidden));

    public Task<IAsyncDisposable> WatchLeftAsync(Func<Task> left) => WatchAsync(WATCH_LEFT, new LeftListener(left));

    public Task<IAsyncDisposable> WatchShownAsync(Func<Task> shown) => WatchAsync(WATCH_SHOWN, new ShownListener(shown));

    public Task<IAsyncDisposable> WatchPhoneAsync(Func<bool, Task> changed) => WatchAsync(WATCH_PHONE, new PhoneListener(changed));

    public Task WhenDrawnAsync() => AskAsync(WHEN_DRAWN);

    public Task<IAsyncDisposable> WatchPressedLinksAsync(Action<string, string> pressed) => WatchAsync(WATCH_PRESSED_LINKS, new PressedLinkListener(pressed));

    public Task<IAsyncDisposable> WatchNearedAsync(Action<string, bool> neared) => WatchAsync(WATCH_NEARED, new NearedLinkListener(neared));

    public Task<bool> IsNarrowAsync() => AskAsync(IS_NARROW);

    public Task<bool> GoBackAsync() => AskAsync(GO_BACK);

    public Task<bool> GoBackToAsync(string path) => AskAsync(GO_BACK_TO, path);

    public Task<bool> GoToPlaceAsync(int place) => AskAsync(GO_TO_PLACE, place);

    /// <summary>What the module's function <paramref name="question" /> answers when given <paramref name="arguments" />; false when the browser cannot run it.</summary>
    private async Task<bool> AskAsync(string question, params object?[] arguments)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return await module.InvokeAsync<bool>(question, arguments);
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
            return new ScriptWatch(await module.InvokeAsync<IJSObjectReference?>(watch, reference), reference);
        }
        catch (JSException)
        {
            return new ScriptWatch(null, reference);
        }
    }
}
