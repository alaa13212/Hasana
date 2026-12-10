using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserClipboard" /> over <c>navigator.clipboard</c>.</summary>
internal sealed class BrowserClipboard(IJSRuntime js) : IBrowserClipboard
{
    private const string WRITE_TEXT = "navigator.clipboard.writeText";

    public async Task<bool> CopyAsync(string text)
    {
        try
        {
            await js.InvokeVoidAsync(WRITE_TEXT, text);
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }
}
