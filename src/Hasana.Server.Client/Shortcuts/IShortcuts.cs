namespace Hasana.Server.Client.Shortcuts;

/// <summary>How Shortcuts stand for the person signed in, and the rows they act on.</summary>
public interface IShortcuts
{
    /// <summary>Raised when the letters are turned on or off, or the keyboard turns out to be a Mac's.</summary>
    event EventHandler? Changed;

    /// <summary>Raised with words to show the person for a moment.</summary>
    event EventHandler<string>? Said;

    /// <summary>Whether Shortcuts that are plain letters or signs, or Shift pressed twice, work.</summary>
    bool HasLetters { get; }

    /// <summary>Whether the keyboard is a Mac's, where Cmd stands for Ctrl.</summary>
    bool IsMac { get; }

    /// <summary>The rows on the screen that Shortcuts act on; null while there are none.</summary>
    IShortcutRows? Rows { get; }

    /// <summary>Turns the letters on or off on this page.</summary>
    void TurnLetters(bool isOn);

    /// <summary>Keeps whether the keyboard is a Mac's.</summary>
    void Recognise(bool isMac);

    /// <summary>Has Shortcuts act on <paramref name="rows" />.</summary>
    void Follow(IShortcutRows rows);

    /// <summary>Stops acting on <paramref name="rows" />, unless others took their place.</summary>
    void Leave(IShortcutRows rows);

    /// <summary>Shows the person <paramref name="words" /> for a moment.</summary>
    void Say(string words);
}
