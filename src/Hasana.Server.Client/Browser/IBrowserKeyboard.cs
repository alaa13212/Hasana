using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>The browser's own actions for keys pressed inside a page element.</summary>
public interface IBrowserKeyboard
{
    /// <summary>
    ///     Stops the browser's own action, such as scrolling the page, for each of <paramref name="keys" /> pressed inside
    ///     <paramref name="element" />, until the returned handle is disposed.
    /// </summary>
    Task<IAsyncDisposable> PreventDefaultsAsync(ElementReference element, IReadOnlyCollection<string> keys);
}
