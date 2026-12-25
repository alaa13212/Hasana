using Hasana.Server.Client.Shortcuts;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/shortcuts.js</c> calls when the key of a Shortcut is pressed.</summary>
public sealed class ShortcutReceiver(Func<ShortcutPress, Task> onPressed)
{
    [JSInvokable]
    public Task PressedAsync(Shortcut shortcut, bool isInPaneField) => onPressed(new ShortcutPress(shortcut, isInPaneField));
}
