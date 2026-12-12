using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Items in lists or columns that the browser lets people drag, by mouse or touch.</summary>
public interface IBrowserDragging
{
    /// <summary>
    ///     Lets the items in the drop lists under <paramref name="root" /> be dragged between them, by their handles when they have
    ///     any, until the returned handle is disposed, passing each drop to <paramref name="onDropped" /> and leaving the items where the page drew them.
    /// </summary>
    Task<IAsyncDisposable> EnableAsync(ElementReference root, Func<ItemDrop, Task> onDropped);
}
