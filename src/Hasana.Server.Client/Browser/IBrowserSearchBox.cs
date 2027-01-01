using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>The browser's side of the search box: its keys, its focus and its place above open dialogs.</summary>
public interface IBrowserSearchBox
{
    /// <summary>
    ///     Keeps the keys that the list of the box takes, pressed in <paramref name="field" />, from the browser, and what had the focus before the field, until the returned handle is disposed.
    ///     <paramref name="box" /> is a dialog drawn in the page.
    /// </summary>
    Task<ISearchBoxHandle> AttachAsync(ElementReference box, ElementReference field);
}
