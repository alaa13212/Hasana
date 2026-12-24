using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserViewer" /> over <c>js/viewer.js</c>.</summary>
internal sealed class BrowserViewer(IJSRuntime js) : IBrowserViewer
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/viewer.js";
    private const string ATTACH = "attach";

    public async Task<IViewerDialog?> AttachAsync(string dialogId, ViewerActions actions)
    {
        DotNetObjectReference<ViewerListener> listener = DotNetObjectReference.Create(new ViewerListener(actions));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            if (await module.InvokeAsync<IJSObjectReference?>(ATTACH, dialogId, listener) is { } dialog)
                return new ViewerDialog(dialog, listener);
        }
        catch (JSException)
        {
        }

        listener.Dispose();
        return null;
    }

    private sealed class ViewerDialog(IJSObjectReference dialog, IDisposable listener) : IViewerDialog
    {
        private const string SHOW = "show";
        private const string KEEP_FOCUS = "keepFocus";
        private const string LEAVE = "leave";
        private const string CLOSE = "close";
        private const string REMOVE = "remove";

        public Task ShowAsync() => CallAsync(SHOW);

        public Task KeepFocusAsync() => CallAsync(KEEP_FOCUS);

        public Task LeaveAsync() => CallAsync(LEAVE);

        public Task CloseAsync() => CallAsync(CLOSE);

        public async ValueTask DisposeAsync()
        {
            await CallAsync(REMOVE);
            await dialog.DisposeAsync();
            listener.Dispose();
        }

        private async Task CallAsync(string function)
        {
            try
            {
                await dialog.InvokeVoidAsync(function);
            }
            catch (JSException)
            {
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }
}
