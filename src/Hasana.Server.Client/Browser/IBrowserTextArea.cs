using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>A multi-line text box on the page that holds Markdown, and the formatted editor over it.</summary>
public interface IBrowserTextArea
{
    /// <summary>
    ///     Shows the text of <paramref name="textArea" /> formatted, in the empty element after it, while the person writes; the text box takes
    ///     each change as Markdown. Dispose once the text box is gone.
    /// </summary>
    Task<IAsyncDisposable> StartEditorAsync(ElementReference textArea, EditorSettings settings);

    /// <summary>Shows the text of <paramref name="textArea" /> in its editor after the page changed it.</summary>
    Task ShowAsync(ElementReference textArea);

    /// <summary>
    ///     Applies <paramref name="format" /> to the text selected in <paramref name="textArea" /> and answers the text box's new
    ///     text; null when the browser could not.
    /// </summary>
    Task<string?> FormatAsync(ElementReference textArea, EditorFormat format);

    /// <summary>Puts <paramref name="markdown" /> where the cursor of <paramref name="textArea" /> is and answers the text box's new text; null when the browser could not.</summary>
    Task<string?> InsertAsync(ElementReference textArea, string markdown);

    /// <summary>The link at the cursor of <paramref name="textArea" />, or the selected words with no address.</summary>
    Task<LinkText> ReadLinkAsync(ElementReference textArea);

    /// <summary>
    ///     Puts <paramref name="link" /> in place of what <see cref="ReadLinkAsync" /> answered, only its words when it has no address, and answers the
    ///     text box's new text; null when the browser could not.
    /// </summary>
    Task<string?> SetLinkAsync(ElementReference textArea, LinkText link);

    /// <summary>
    ///     Puts <paramref name="markdown" /> in place of what <see cref="EditorSettings.Typed" /> last told of <paramref name="textArea" />, and answers
    ///     the text box's new text; null when the browser could not.
    /// </summary>
    Task<string?> ReplaceTypedAsync(ElementReference textArea, string markdown);

    /// <summary>
    ///     Types <paramref name="sign" /> at the cursor of <paramref name="textArea" />, which opens its menu, or closes the menu that is open; answers the
    ///     text box's new text, null when the browser could not.
    /// </summary>
    Task<string?> TypeSignAsync(ElementReference textArea, char sign);

    /// <summary>Shows <paramref name="box" /> at the cursor of <paramref name="textArea" />; null once none is on the page.</summary>
    Task ShowBoxAsync(ElementReference textArea, EditorBox? box);

    /// <summary>Asks again for each picture in the text of <paramref name="textArea" /> that did not show.</summary>
    Task RefreshPicturesAsync(ElementReference textArea);

    /// <summary>
    ///     Runs <paramref name="pasted" /> each time pictures, with no text, are pasted into <paramref name="textArea" />, which then
    ///     holds them for <see cref="IBrowserFiles.SendAsync" />; dispose once the text box is gone.
    /// </summary>
    Task<IDisposable> WatchPastedImagesAsync(ElementReference textArea, Func<Task> pasted);
}
