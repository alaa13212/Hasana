using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/page.js</c> calls as a link that names one thing is pressed, before the page it leads to opens.</summary>
internal sealed class PressedLinkListener(Action<string, string> pressed)
{
    [JSInvokable]
    public void Pressed(string address, string name) => pressed(address, name);
}
