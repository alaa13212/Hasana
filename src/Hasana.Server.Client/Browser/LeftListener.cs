using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/page.js</c> calls as the page is closed or left for another.</summary>
internal sealed class LeftListener(Func<Task> left)
{
    [JSInvokable]
    public Task LeftAsync() => left();
}
