using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserDragging" /> over SortableJS, through <c>js/dragging.js</c>.</summary>
internal sealed class BrowserDragging(IJSRuntime js) : IBrowserDragging
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/dragging.js";
    private const string ENABLE_DRAGGING = "enableDragging";

    public async Task<IAsyncDisposable> EnableAsync(ElementReference root, Func<TaskDrop, Task> onDropped)
    {
        DotNetObjectReference<DropReceiver> receiver = DotNetObjectReference.Create(new DropReceiver(onDropped));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new Dragging(await module.InvokeAsync<IJSObjectReference>(ENABLE_DRAGGING, root, receiver), receiver);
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
    private sealed class DropReceiver(Func<TaskDrop, Task> onDropped)
    {
        [JSInvokable]
        public Task OnDropped(TaskDrop drop) => onDropped(drop);
    }
}
