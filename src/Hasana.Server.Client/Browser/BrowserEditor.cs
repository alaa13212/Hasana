using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserEditor" /> over an editable element from <c>js/editor.js</c>.</summary>
internal sealed class BrowserEditor(IJSRuntime js) : IBrowserEditor
{
    private const string ATTACH = "attach";
    private const string FORMAT = "format";
    private const string IMPORT = "import";
    private const string MODULE = "./js/editor.js";

    public async Task<IAsyncDisposable> AttachAsync(EditorBinding binding)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            DotNetObjectReference<EditListener> listener = DotNetObjectReference.Create(new EditListener(binding.OnChanged));
            return new EditorHandle(await module.InvokeAsync<IJSObjectReference>(ATTACH, binding.Element, binding.Html, listener), listener);
        }
        catch (JSException)
        {
            return NoHandle.INSTANCE;
        }
    }

    public async Task FormatAsync(ElementReference element, EditorFormat format)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(FORMAT, element, JsonNamingPolicy.CamelCase.ConvertName(format.ToString()));
        }
        catch (JSException)
        {
        }
    }

    /// <summary>What the editable element calls after each edit.</summary>
    internal sealed class EditListener(Func<string, Task> onChanged)
    {
        [JSInvokable("Changed")]
        public Task ChangedAsync(string html) => onChanged(html);
    }

    /// <summary>An editable element's <c>input</c> listener that disposing removes.</summary>
    private sealed class EditorHandle(IJSObjectReference editor, IDisposable listener) : IAsyncDisposable
    {
        private const string REMOVE = "remove";

        public async ValueTask DisposeAsync()
        {
            listener.Dispose();
            try
            {
                await editor.InvokeVoidAsync(REMOVE);
                await editor.DisposeAsync();
            }
            catch (JSException)
            {
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }

    /// <summary>The handle returned when the browser could not attach an editor.</summary>
    private sealed class NoHandle : IAsyncDisposable
    {
        public static readonly NoHandle INSTANCE = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
