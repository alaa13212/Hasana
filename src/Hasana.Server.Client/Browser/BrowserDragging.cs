using Hasana.Server.Client.Timelines;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserDragging" /> through <c>js/dragging.js</c>, which drags items with SortableJS and draws lines itself, and <c>js/timeline.js</c>.</summary>
internal sealed class BrowserDragging(IJSRuntime js) : IBrowserDragging
{
    private const string IMPORT = "import";
    private const string LISTS = "./js/dragging.js";
    private const string TIMELINE = "./js/timeline.js";
    private const string ENABLE_DRAGGING = "enableDragging";
    private const string ENABLE_SLOT_DRAGGING = "enableSlotDragging";
    private const string ENABLE_TIMELINE_DRAGGING = "enableTimelineDragging";
    private const string ENABLE_DRAWING = "enableDrawing";

    public Task<IAsyncDisposable> EnableAsync(ElementReference root, Func<ItemDrop, Task> onDropped) =>
        EnableWithAsync(new Enabling(LISTS, ENABLE_DRAGGING, root), new DropReceiver(onDropped));

    public Task<IAsyncDisposable> EnableSlotsAsync(ElementReference root, Func<SlotDrop, Task> onDropped) =>
        EnableWithAsync(new Enabling(LISTS, ENABLE_SLOT_DRAGGING, root), new SlotDropReceiver(onDropped));

    public Task<IAsyncDisposable> EnableTimelineAsync(ElementReference scroll, Func<TimelineDrag, Task> onDragged) =>
        EnableWithAsync(new Enabling(TIMELINE, ENABLE_TIMELINE_DRAGGING, scroll), new TimelineDragReceiver(onDragged));

    public Task<IAsyncDisposable> EnableDrawingAsync(ElementReference root, Func<DrawnLine, Task> onDrawn) =>
        EnableWithAsync(new Enabling(LISTS, ENABLE_DRAWING, root), new DrawnLineReceiver(onDrawn));

    /// <summary>Switches dragging on as <paramref name="enabling" /> says, passing the drops to <paramref name="receiving" />.</summary>
    private async Task<IAsyncDisposable> EnableWithAsync<TReceiver>(Enabling enabling, TReceiver receiving)
        where TReceiver : class
    {
        DotNetObjectReference<TReceiver> receiver = DotNetObjectReference.Create(receiving);
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, enabling.Module);
            return new Dragging(await module.InvokeAsync<IJSObjectReference>(enabling.Function, enabling.Root, receiver), receiver);
        }
        catch (JSException)
        {
            receiver.Dispose();
            return Dragging.NONE;
        }
    }

    /// <summary>The dragging that disposing switches off.</summary>
    private sealed class Dragging(IJSObjectReference? handle, IDisposable? receiver) : IAsyncDisposable
    {
        private const string REMOVE = "remove";

        public static readonly Dragging NONE = new(null, null);

        public async ValueTask DisposeAsync()
        {
            receiver?.Dispose();
            if (handle is null)
                return;

            try
            {
                await handle.InvokeVoidAsync(REMOVE);
                await handle.DisposeAsync();
            }
            catch (JSException)
            {
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }

    /// <summary>Takes the lines the script reports.</summary>
    private sealed class DrawnLineReceiver(Func<DrawnLine, Task> onDrawn)
    {
        [JSInvokable]
        public Task OnLineDrawn(DrawnLine line) => onDrawn(line);
    }

    /// <summary>Takes the drops the script reports.</summary>
    private sealed class DropReceiver(Func<ItemDrop, Task> onDropped)
    {
        [JSInvokable]
        public Task OnDropped(ItemDrop drop) => onDropped(drop);
    }

    /// <summary>The script and its function that switches dragging on, and the element it does so under.</summary>
    private readonly record struct Enabling(string Module, string Function, ElementReference Root);

    /// <summary>Takes the drops on slots the script reports.</summary>
    private sealed class SlotDropReceiver(Func<SlotDrop, Task> onDropped)
    {
        [JSInvokable]
        public Task OnSlotDropped(SlotDrop drop) => onDropped(drop);
    }

    /// <summary>Takes the drags of a Timeline's bars the script reports.</summary>
    private sealed class TimelineDragReceiver(Func<TimelineDrag, Task> onDragged)
    {
        [JSInvokable]
        public Task OnDragged(TimelineDrag drag) => onDragged(drag);
    }
}
