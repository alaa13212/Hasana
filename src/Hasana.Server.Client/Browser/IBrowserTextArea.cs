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
}
