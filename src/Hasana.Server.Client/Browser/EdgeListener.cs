using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/keyboard.js</c> calls when an arrow key is pressed in a text box whose caret it cannot move.</summary>
internal sealed class EdgeListener(Func<Task> left)
{
    [JSInvokable]
    public Task LeftAsync() => left();
}
