using System.Text.Json;
using Hasana.Domain.Comments;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserTextArea" /> over <c>js/textarea.js</c>.</summary>
internal sealed class BrowserTextArea(IJSRuntime js) : IBrowserTextArea
{
    private const string EDIT_TABLE = "editTable";
    private const string FLUSH = "flush";
    private const string FORMAT = "format";
    private const string IMPORT = "import";
    private const string OFFER_FILES = "offerFiles";
    private const string PICK_FILES = "pickFiles";
    private const string PUT_FILE = "putFile";
    private const string READ_HTML = "readHtml";
    private const string READ_LINK = "readLink";
    private const string REFRESH_FILES = "refreshFiles";
    private const string REMOVE_FILE = "removeFile";
    private const string REPLACE_TYPED = "replaceTyped";
    private const string SET_LINK = "setLink";
    private const string SET_PICTURE_SIZE = "setPictureSize";
    private const string SHOW = "showText";
    private const string SHOW_BOX = "showBox";
    private const string START = "startEditing";
    private const string TYPE_SIGN = "typeSign";
    private const string UNDO = "undo";
    private const string MODULE = "./js/textarea.js";

    public async Task<IAsyncDisposable> StartEditorAsync(ElementReference textArea, EditorSettings settings)
    {
        DotNetObjectReference<EditorListener> listener = DotNetObjectReference.Create(new EditorListener(settings));
        return new StartedEditor(await AskAsync<IJSObjectReference>(START, textArea, settings, listener), listener);
    }

    public Task ShowAsync(ElementReference textArea) => TellAsync(SHOW, textArea);

    public Task<string?> FormatAsync(ElementReference textArea, EditorFormat format) =>
        AskAsync<string>(FORMAT, textArea, NameOf(format));

    public Task<string?> EditTableAsync(ElementReference textArea, TableEdit edit) => AskAsync<string>(EDIT_TABLE, textArea, NameOf(edit));

    public Task<string?> UndoAsync(ElementReference textArea) => AskAsync<string>(UNDO, textArea);

    public async Task<LinkText> ReadLinkAsync(ElementReference textArea) => await AskAsync<LinkText>(READ_LINK, textArea) ?? new LinkText(string.Empty, string.Empty);

    public Task<string?> SetLinkAsync(ElementReference textArea, LinkText link) => AskAsync<string>(SET_LINK, textArea, link);

    public Task<string?> ReplaceTypedAsync(ElementReference textArea, string markdown) => AskAsync<string>(REPLACE_TYPED, textArea, markdown);

    public Task<string?> TypeSignAsync(ElementReference textArea, char sign) => AskAsync<string>(TYPE_SIGN, textArea, sign);

    public Task ShowBoxAsync(ElementReference textArea, EditorBox? box) => TellAsync(SHOW_BOX, textArea, box);

    public Task RefreshFilesAsync(ElementReference textArea) => TellAsync(REFRESH_FILES, textArea);

    public Task<string?> RemoveFileAsync(ElementReference textArea, string address) => AskAsync<string>(REMOVE_FILE, textArea, address);

    public Task FlushAsync(ElementReference textArea) => TellAsync(FLUSH, textArea);

    public Task<string?> ReadHtmlAsync(ElementReference textArea) => AskAsync<string>(READ_HTML, textArea);

    public Task PickFilesAsync(ElementReference textArea) => TellAsync(PICK_FILES, textArea);

    public Task OfferFilesAsync(ElementReference textArea, ElementReference source) => TellAsync(OFFER_FILES, textArea, source);

    public Task<string?> PutFileAsync(ElementReference textArea, FileInText file) => AskAsync<string>(PUT_FILE, textArea, file.Key, file.Markdown);

    public Task<string?> SetPictureSizeAsync(ElementReference textArea, PictureSize size) => AskAsync<string>(SET_PICTURE_SIZE, textArea, MentionLink.AddressNameOf(size));

    /// <summary>What the script calls <paramref name="value" />.</summary>
    private static string NameOf<TValue>(TValue value) where TValue : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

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
