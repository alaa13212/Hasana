using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/elements.js</c> calls when a box is scrolled near an element in it.</summary>
internal sealed class NearedListener(Func<Task> neared)
{
    [JSInvokable]
    public Task NearedAsync() => neared();
}
