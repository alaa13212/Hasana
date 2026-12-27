using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Selecting;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserSelecting" /> over <c>js/selecting.js</c>.</summary>
internal sealed class BrowserSelecting(IJSRuntime js) : IBrowserSelecting
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/selecting.js";
    private const string LISTEN = "listen";
    private const string LISTEN_FOR_MENUS = "listenForMenus";

    public async Task<IRowMarks> ListenAsync(ISelectableRows rows)
    {
        DotNetObjectReference<RowReceiver> receiver = DotNetObjectReference.Create(new RowReceiver(rows));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new RowMarks(await module.InvokeAsync<IJSObjectReference>(LISTEN, receiver), receiver);
        }
        catch (JSException)
        {
            return new RowMarks(null, receiver);
        }
    }

    public async Task<IAsyncDisposable> ListenForMenusAsync(IRowMenus menus, IReadOnlyList<string> within)
    {
        DotNetObjectReference<MenuReceiver> receiver = DotNetObjectReference.Create(new MenuReceiver(menus));
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new RowMarks(await module.InvokeAsync<IJSObjectReference>(LISTEN_FOR_MENUS, receiver, within), receiver);
        }
        catch (JSException)
        {
            return new RowMarks(null, receiver);
        }
    }

    /// <summary>The script's listener for <paramref name="receiver" />, if it could add one.</summary>
    private sealed class RowMarks(IJSObjectReference? listener, IDisposable receiver) : IRowMarks
    {
        private const string MARK = "mark";

        public async Task MarkAsync(IReadOnlyList<string> rowIds, IReadOnlyList<string> selectedIds)
        {
            try
            {
                if (listener is not null)
                    await listener.InvokeVoidAsync(MARK, rowIds, selectedIds);
            }
            catch (JSException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (listener is not null)
                await listener.RemoveAsync();

            receiver.Dispose();
        }
    }
}
