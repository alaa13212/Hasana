using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/page.js</c> calls when the page is hidden or left.</summary>
internal sealed class HiddenListener(Func<Task> hidden)
{
    [JSInvokable]
    public Task HiddenAsync() => hidden();
}
