using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>A page element the person types formatted text into.</summary>
public interface IBrowserEditor
{
    /// <summary>
    ///     Makes the binding's element hold its HTML and tells its callback the HTML after each edit, until the returned handle is
    ///     disposed.
    /// </summary>
    Task<IAsyncDisposable> AttachAsync(EditorBinding binding);

    /// <summary>Applies <paramref name="format" /> to the text selected in <paramref name="element" />.</summary>
    Task FormatAsync(ElementReference element, EditorFormat format);
}
