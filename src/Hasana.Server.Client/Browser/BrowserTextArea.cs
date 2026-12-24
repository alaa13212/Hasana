using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserTextArea" /> over <c>js/textarea.js</c>.</summary>
internal sealed class BrowserTextArea(IJSRuntime js) : IBrowserTextArea
{
    private const string FORMAT = "format";
    private const string IMPORT = "import";
    private const string INSERT = "insert";
    private const string READ_LINK = "readLink";
    private const string REFRESH_PICTURES = "refreshPictures";
    private const string REPLACE_TYPED = "replaceTyped";
    private const string SET_LINK = "setLink";
    private const string SHOW = "showText";
    private const string SHOW_BOX = "showBox";
    private const string START = "startEditing";
    private const string TYPE_SIGN = "typeSign";
    private const string WATCH_PASTED_IMAGES = "watchPastedImages";
    private const string MODULE = "./js/textarea.js";

    public async Task<IAsyncDisposable> StartEditorAsync(ElementReference textArea, EditorSettings settings)
    {
        DotNetObjectReference<EditorListener> listener = DotNetObjectReference.Create(new EditorListener(settings));
        return new StartedEditor(await AskAsync<IJSObjectReference>(START, textArea, settings, listener), listener);
    }

    public Task ShowAsync(ElementReference textArea) => TellAsync(SHOW, textArea);

    public Task<string?> FormatAsync(ElementReference textArea, EditorFormat format) =>
        AskAsync<string>(FORMAT, textArea, JsonNamingPolicy.CamelCase.ConvertName(format.ToString()));

    public Task<string?> InsertAsync(ElementReference textArea, string markdown) => AskAsync<string>(INSERT, textArea, markdown);

    public async Task<LinkText> ReadLinkAsync(ElementReference textArea) => await AskAsync<LinkText>(READ_LINK, textArea) ?? new LinkText(string.Empty, string.Empty);

    public Task<string?> SetLinkAsync(ElementReference textArea, LinkText link) => AskAsync<string>(SET_LINK, textArea, link);

    public Task<string?> ReplaceTypedAsync(ElementReference textArea, string markdown) => AskAsync<string>(REPLACE_TYPED, textArea, markdown);

    public Task<string?> TypeSignAsync(ElementReference textArea, char sign) => AskAsync<string>(TYPE_SIGN, textArea, sign);

    public Task ShowBoxAsync(ElementReference textArea, EditorBox? box) => TellAsync(SHOW_BOX, textArea, box);

    public Task RefreshPicturesAsync(ElementReference textArea) => TellAsync(REFRESH_PICTURES, textArea);

    public async Task<IDisposable> WatchPastedImagesAsync(ElementReference textArea, Func<Task> pasted)
    {
        DotNetObjectReference<PasteListener> listener = DotNetObjectReference.Create(new PasteListener(pasted));
        await TellAsync(WATCH_PASTED_IMAGES, textArea, listener);
        return listener;
    }

    /// <summary>What <paramref name="function" /> of the module answers; null when the browser could not run it.</summary>
    private async Task<T?> AskAsync<T>(string function, params object?[] arguments) where T : class
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return await module.InvokeAsync<T>(function, arguments);
        }
        catch (JSException)
        {
            return null;
        }
    }

    private Task TellAsync(string function, params object?[] arguments) => AskAsync<IJSVoidResult>(function, arguments);
}
