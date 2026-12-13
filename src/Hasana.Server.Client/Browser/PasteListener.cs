using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/textarea.js</c> calls when a picture is pasted into a text box it watches.</summary>
internal sealed class PasteListener(Func<Task> pasted)
{
    [JSInvokable]
    public Task PastedAsync() => pasted();
}
