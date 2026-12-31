using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>A formatted editor on the page, which goes away when disposed.</summary>
internal sealed class StartedEditor(IJSObjectReference editor, IDisposable listener) : IAsyncDisposable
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
    }
}
