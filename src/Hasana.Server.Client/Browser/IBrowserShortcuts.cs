using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Browser;

/// <summary>The browser's keyboard, heard anywhere on the page.</summary>
public interface IBrowserShortcuts
{
    /// <summary>
    ///     Runs <paramref name="onPressed" /> with the Shortcut of each of <paramref name="keys" /> pressed where it may act, and has Escape
    ///     close what is on top, until the returned handle is disposed; null when the browser could not listen.
    /// </summary>
    Task<IShortcutListener?> ListenAsync(IReadOnlyList<ShortcutKey> keys, Func<Shortcut, Task> onPressed);

    /// <summary>
    ///     Marks the row with <paramref name="elementId" /> as the highlighted one, and no other. With <paramref name="shouldReach" />, it is
    ///     also scrolled into view and its name gets focus.
    /// </summary>
    Task HighlightAsync(string? elementId, bool shouldReach);
}
