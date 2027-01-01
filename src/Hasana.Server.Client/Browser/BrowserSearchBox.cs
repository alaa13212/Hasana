using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserSearchBox" /> over <c>js/searchBox.js</c>.</summary>
internal sealed class BrowserSearchBox(IJSRuntime js) : IBrowserSearchBox
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/searchBox.js";
    private const string ATTACH = "attach";

    public async Task<ISearchBoxHandle> AttachAsync(ElementReference box, ElementReference field)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return new Handle(await module.InvokeAsync<IJSObjectReference>(ATTACH, box, field));
        }
        catch (JSException)
        {
            return new Handle(null);
        }
    }

    /// <summary>The box in the browser; null when the browser could not attach to it.</summary>
    private sealed class Handle(IJSObjectReference? attached) : ISearchBoxHandle
    {
        private const string ENTER = "enter";
        private const string LEAVE = "leave";
        private const string SETTLE = "settle";

        public Task EnterAsync() => CallAsync(ENTER);

        public Task LeaveAsync() => CallAsync(LEAVE);

        public Task SettleAsync() => CallAsync(SETTLE);

        public ValueTask DisposeAsync() => attached?.RemoveAsync() ?? ValueTask.CompletedTask;

        private async Task CallAsync(string function)
        {
            if (attached is null)
                return;

            try
            {
                await attached.InvokeVoidAsync(function);
            }
            catch (JSException)
            {
            }
        }
    }
}
