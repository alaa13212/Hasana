using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>A formatted editor on the page, which goes away when disposed; null <paramref name="editor" /> when the browser could not start it.</summary>
internal sealed class StartedEditor(IJSObjectReference? editor, IDisposable listener) : IAsyncDisposable
{
    private const string REMOVE = "remove";

    public async ValueTask DisposeAsync()
    {
        listener.Dispose();
        if (editor is null)
            return;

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
