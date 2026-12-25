using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/clipboard.js</c> calls with the lines a one-line text box says once several were pasted into it.</summary>
internal sealed class PastedLinesListener(Func<string, Task> pasted)
{
    [JSInvokable]
    public Task PastedAsync(string lines) => pasted(lines);
}
