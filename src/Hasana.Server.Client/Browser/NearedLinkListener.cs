using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/page.js</c> calls as the pointer or focus rests on something that opens an address, or as that is pressed.</summary>
internal sealed class NearedLinkListener(Action<string, bool> neared)
{
    [JSInvokable]
    public void Neared(string address, bool isPressed) => neared(address, isPressed);
}
