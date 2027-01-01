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

    /// <summary>The task in the pane that Shortcuts act on; null while no pane is open.</summary>
    IShortcutTask? OpenTask { get; }

    /// <summary>The search box on the screen; null while there is none.</summary>
    IShortcutBox? Box { get; }

    /// <summary>Turns the letters on or off on this page.</summary>
    void TurnLetters(bool isOn);

    /// <summary>Keeps whether the keyboard is a Mac's.</summary>
    void Recognise(bool isMac);

    /// <summary>Has Shortcuts act on <paramref name="rows" />.</summary>
    void Follow(IShortcutRows rows);

    /// <summary>Stops acting on <paramref name="rows" />, unless others took their place.</summary>
    void Leave(IShortcutRows rows);

    /// <summary>Has Shortcuts act on <paramref name="task" />.</summary>
    void Follow(IShortcutTask task);

    /// <summary>Stops acting on <paramref name="task" />, unless another took its place.</summary>
    void Leave(IShortcutTask task);

    /// <summary>Has Shortcuts open <paramref name="box" />.</summary>
    void Follow(IShortcutBox box);

    /// <summary>Stops opening <paramref name="box" />, unless another took its place.</summary>
    void Leave(IShortcutBox box);

    /// <summary>Leaves <paramref name="action" /> for the pane of the task <paramref name="taskId" />, which is about to open.</summary>
    void Await(long taskId, TaskAction action);

    /// <summary>Takes the action left for the pane of the task <paramref name="taskId" />; null when none was. What was left for another task is forgotten.</summary>
    TaskAction? TakeAwaited(long taskId);

    /// <summary>Shows the person <paramref name="words" /> for a moment.</summary>
    void Say(string words);
}
