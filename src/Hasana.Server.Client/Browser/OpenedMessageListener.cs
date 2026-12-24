using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/push.js</c> calls when the person opens a push message.</summary>
internal sealed class OpenedMessageListener(Func<string, Task> open)
{
    [JSInvokable]
    public Task OpenAsync(string address) => open(address);
}
