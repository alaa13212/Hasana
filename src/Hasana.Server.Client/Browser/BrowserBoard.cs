using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserBoard" /> over SortableJS, through <c>js/board.js</c>.</summary>
internal sealed class BrowserBoard(IJSRuntime js) : IBrowserBoard
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/board.js";
    private const string ENABLE_DRAGGING = "enableDragging";

    public async Task<IAsyncDisposable> EnableDraggingAsync(ElementReference board, Func<BoardDrop, Task> onDropped)
    {
        DotNetObjectReference<DropReceiver> receiver = DotNetObjectReference.Create(new DropReceiver(onDropped));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new Dragging(await module.InvokeAsync<IJSObjectReference>(ENABLE_DRAGGING, board, receiver), receiver);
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

    /// <summary>Takes the drops the script reports.</summary>
    private sealed class DropReceiver(Func<BoardDrop, Task> onDropped)
    {
        [JSInvokable]
        public Task OnDropped(BoardDrop drop) => onDropped(drop);
    }
}
