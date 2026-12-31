using Hasana.Domain.Comments;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>A multi-line text box on the page that holds Markdown, and the formatted editor over it.</summary>
public interface IBrowserTextArea
{
    /// <summary>
    ///     Shows the text of <paramref name="textArea" /> formatted, in the empty element after it, while the person writes, and each text the page
    ///     puts there later; the text box takes each change as Markdown. Dispose once the text box is gone.
    /// </summary>
    Task<IAsyncDisposable> StartEditorAsync(ElementReference textArea, EditorSettings settings);

    /// <summary>
    ///     Applies <paramref name="format" /> to the text selected in <paramref name="textArea" /> and answers the text box's new
    ///     text; null when the browser could not.
    /// </summary>
    Task<string?> FormatAsync(ElementReference textArea, EditorFormat format);

    /// <summary>Makes <paramref name="edit" /> to the table the cursor of <paramref name="textArea" /> is in and answers the text box's new text; null when the browser could not.</summary>
    Task<string?> EditTableAsync(ElementReference textArea, TableEdit edit);

    /// <summary>Takes back the last change of the text of <paramref name="textArea" /> and answers the text box's new text; null when the browser could not.</summary>
    Task<string?> UndoAsync(ElementReference textArea);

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

    /// <summary>Asks again for each file in the text of <paramref name="textArea" /> that did not show.</summary>
    Task RefreshFilesAsync(ElementReference textArea);

    /// <summary>
    ///     Takes the file at <paramref name="address" /> out of the text of <paramref name="textArea" />, with the cursor left where it is, and answers
    ///     the text box's new text; null when no formatted editor shows the text.
    /// </summary>
    Task<string?> RemoveFileAsync(ElementReference textArea, string address);

    /// <summary>Has <paramref name="textArea" /> take what was typed in its editor up to now.</summary>
    Task FlushAsync(ElementReference textArea);

    /// <summary>Lets the person choose files for the text of <paramref name="textArea" />, which <see cref="EditorSettings.FilesOffered" /> then hears of.</summary>
    Task PickFilesAsync(ElementReference textArea);

    /// <summary>Takes the files picked in <paramref name="source" />, a file input, for the text of <paramref name="textArea" />, which <see cref="EditorSettings.FilesOffered" /> then hears of; whether it took any, which it cannot while its editor's script is missing.</summary>
    Task<bool> OfferFilesAsync(ElementReference textArea, ElementReference source);

    /// <summary>
    ///     Puts what stands for <paramref name="file" /> where it was pasted, dropped or chosen in <paramref name="textArea" />, and answers
    ///     the text box's new text; null when the browser could not.
    /// </summary>
    Task<string?> PutFileAsync(ElementReference textArea, FileInText file);

    /// <summary>The HTML that a page shows for <paramref name="markdown" />, by the editor of <paramref name="textArea" />; null while the person writes in the text box itself or when the browser could not make it.</summary>
    Task<string?> ReadHtmlAsync(ElementReference textArea, string markdown);

    /// <summary>Shows the picture selected in <paramref name="textArea" /> in <paramref name="size" /> and answers the text box's new text; null when the browser could not.</summary>
    Task<string?> SetPictureSizeAsync(ElementReference textArea, PictureSize size);
}
