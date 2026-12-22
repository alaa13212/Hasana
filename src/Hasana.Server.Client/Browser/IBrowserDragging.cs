using Hasana.Server.Client.Timelines;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Items in lists or columns, and bars on a Timeline, that the browser lets people drag, by mouse or touch.</summary>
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

    /// <summary>
    ///     Lets the bars of the Timeline that <paramref name="scroll" /> scrolls be dragged by whole days until the returned handle is disposed, passing each
    ///     day a drag comes to and how it ends to <paramref name="onDragged" /> and leaving the bars where the page draws them.
    /// </summary>
    Task<IAsyncDisposable> EnableTimelineAsync(ElementReference scroll, Func<TimelineDrag, Task> onDragged);
}
