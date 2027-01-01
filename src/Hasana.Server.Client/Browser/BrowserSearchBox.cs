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

        public Task<bool> EnterAsync(bool isBackInField) => TryCallAsync(ENTER, isBackInField);

        public Task LeaveAsync() => TryCallAsync(LEAVE);

        public Task SettleAsync() => TryCallAsync(SETTLE);

        public ValueTask DisposeAsync() => attached?.RemoveAsync() ?? ValueTask.CompletedTask;

        /// <summary>Calls <paramref name="function" />; false when the browser could not.</summary>
        private async Task<bool> TryCallAsync(string function, params object[] arguments)
        {
            if (attached is null)
                return false;

            try
            {
                await attached.InvokeVoidAsync(function, arguments);
                return true;
            }
            catch (JSException)
            {
                return false;
            }
        }
    }
}
