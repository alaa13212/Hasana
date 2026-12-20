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

    /// <summary>
    ///     Lets the items of the slot lists under <paramref name="root" />, as lists come and go there, be dragged onto its slots until the returned handle
    ///     is disposed, passing each drop to <paramref name="onDropped" /> and leaving the items where the page drew them.
    /// </summary>
    Task<IAsyncDisposable> EnableSlotsAsync(ElementReference root, Func<SlotDrop, Task> onDropped);
}
