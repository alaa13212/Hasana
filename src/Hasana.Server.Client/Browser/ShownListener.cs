using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/page.js</c> calls when the page shows again after it was hidden.</summary>
internal sealed class ShownListener(Func<Task> shown)
{
    [JSInvokable]
    public Task ShownAsync() => shown();
}
