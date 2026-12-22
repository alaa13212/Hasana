using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>What the browser lets people drag, by mouse or touch: items in lists, columns or slots, and lines from one bar of a chart to another.</summary>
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
    ///     Lets a line be drawn from the dot of a bar under <paramref name="root" />, which scrolls at its edges meanwhile, onto another bar until the returned
    ///     handle is disposed, passing each to <paramref name="onDrawn" />, and lets Enter and Space click the line that has focus.
    /// </summary>
    Task<IAsyncDisposable> EnableDrawingAsync(ElementReference root, Func<DrawnLine, Task> onDrawn);
}
