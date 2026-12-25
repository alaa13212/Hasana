using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserShortcuts" /> whose keys the test presses, and which records the row highlighted.</summary>
internal sealed class StubBrowserShortcuts : IBrowserShortcuts
{
    private Func<ShortcutPress, Task>? _onPressed;

    /// <summary>Whether the keyboard is a Mac's.</summary>
    public bool IsMac { get; init; }

    /// <summary>The element id of the row highlighted; null for none yet.</summary>
    public string? Highlighted { get; private set; }

    /// <summary>How many times the highlight was marked again after the page was drawn, without moving focus.</summary>
    public int Redrawn { get; private set; }

    /// <summary>Whether plain letters are heard; null until the page has said.</summary>
    public bool? HasLetters { get; private set; }

    /// <summary>Whether the page still listens.</summary>
    public bool IsListening { get; private set; }

    public Task<IShortcutListener?> ListenAsync(IReadOnlyList<ShortcutKey> keys, Func<ShortcutPress, Task> onPressed)
    {
        _onPressed = onPressed;
        IsListening = true;
        return Task.FromResult<IShortcutListener?>(new Listener(this));
    }

    public Task HighlightAsync(string? elementId, bool shouldReach)
    {
        Highlighted = elementId;
        if (!shouldReach)
            Redrawn++;

        return Task.CompletedTask;
    }

    /// <summary>Presses the key of <paramref name="shortcut" />, in a field of the pane or anywhere else.</summary>
    public Task PressAsync(Shortcut shortcut, bool isInPaneField = false) => _onPressed!(new ShortcutPress(shortcut, isInPaneField));

    private sealed class Listener(StubBrowserShortcuts keyboard) : IShortcutListener
    {
        public bool IsMac => keyboard.IsMac;

        public Task TurnLettersAsync(bool isOn)
        {
            keyboard.HasLetters = isOn;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            keyboard.IsListening = false;
            return ValueTask.CompletedTask;
        }
    }
}
