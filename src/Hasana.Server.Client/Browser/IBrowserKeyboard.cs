using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>The keys pressed inside a page element.</summary>
public interface IBrowserKeyboard
{
    /// <summary>
    ///     Stops the browser's own action, such as scrolling the page, for each of <paramref name="keys" /> pressed inside
    ///     <paramref name="element" />.
    /// </summary>
    Task PreventDefaultsAsync(ElementReference element, IReadOnlyCollection<string> keys);
}
