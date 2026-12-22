using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserDragging" /> through <c>js/dragging.js</c>, which drags items with SortableJS and draws lines itself.</summary>
internal sealed class BrowserDragging(IJSRuntime js) : IBrowserDragging
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/dragging.js";
    private const string ENABLE_DRAGGING = "enableDragging";
    private const string ENABLE_SLOT_DRAGGING = "enableSlotDragging";
    private const string ENABLE_DRAWING = "enableDrawing";

    public Task<IAsyncDisposable> EnableAsync(ElementReference root, Func<ItemDrop, Task> onDropped) =>
        EnableWithAsync(new Enabling(ENABLE_DRAGGING, root), new DropReceiver(onDropped));

    public Task<IAsyncDisposable> EnableSlotsAsync(ElementReference root, Func<SlotDrop, Task> onDropped) =>
        EnableWithAsync(new Enabling(ENABLE_SLOT_DRAGGING, root), new SlotDropReceiver(onDropped));

    public Task<IAsyncDisposable> EnableDrawingAsync(ElementReference root, Func<DrawnLine, Task> onDrawn) =>
        EnableWithAsync(new Enabling(ENABLE_DRAWING, root), new DrawnLineReceiver(onDrawn));

    /// <summary>Switches dragging on as <paramref name="enabling" /> says, passing the drops to <paramref name="receiving" />.</summary>
    private async Task<IAsyncDisposable> EnableWithAsync<TReceiver>(Enabling enabling, TReceiver receiving)
        where TReceiver : class
    {
        DotNetObjectReference<TReceiver> receiver = DotNetObjectReference.Create(receiving);
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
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

    /// <summary>The script's function that switches dragging on, and the element it does so under.</summary>
    private readonly record struct Enabling(string Function, ElementReference Root);

    /// <summary>Takes the drops on slots the script reports.</summary>
    private sealed class SlotDropReceiver(Func<SlotDrop, Task> onDropped)
    {
        [JSInvokable]
        public Task OnSlotDropped(SlotDrop drop) => onDropped(drop);
    }
}
