using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>A multi-line text box on the page whose selected text the browser edits.</summary>
public interface IBrowserTextArea
{
    /// <summary>
    ///     Applies <paramref name="format" /> to the text selected in <paramref name="textArea" /> and answers the text box's new
    ///     text; null when the browser could not.
    /// </summary>
    Task<string?> FormatAsync(ElementReference textArea, EditorFormat format);

    /// <summary>Puts <paramref name="text" /> where the cursor of <paramref name="textArea" /> is and answers the text box's new text; null when the browser could not.</summary>
    Task<string?> InsertAsync(ElementReference textArea, string text);

    /// <summary>
    ///     Runs <paramref name="pasted" /> each time pictures, with no text, are pasted into <paramref name="textArea" />, which then
    ///     holds them for <see cref="IBrowserFiles.SendAsync" />; dispose once the text box is gone.
    /// </summary>
    Task<IDisposable> WatchPastedImagesAsync(ElementReference textArea, Func<Task> pasted);
}
