using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>The browser's own actions for keys pressed inside a page element.</summary>
public interface IBrowserKeyboard
{
    /// <summary>
    ///     Stops the browser's own action, such as scrolling the page, for each of <paramref name="keys" /> pressed on
    ///     <paramref name="element" /> or inside it, but for boxes to type in inside it, until the returned handle is disposed.
    /// </summary>
    Task<IAsyncDisposable> PreventDefaultsAsync(ElementReference element, IReadOnlyCollection<string> keys);

    /// <summary>
    ///     Runs <paramref name="left" /> each time the arrow key that reads back is pressed in a text box inside <paramref name="element" /> where it moves no caret, or on an option there,
    ///     until the returned handle is disposed.
    /// </summary>
    Task<IAsyncDisposable> WatchEdgeAsync(ElementReference element, Func<Task> left);
}
