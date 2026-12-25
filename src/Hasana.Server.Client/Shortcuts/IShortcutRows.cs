namespace Hasana.Server.Client.Shortcuts;

/// <summary>The rows on the screen that Shortcuts move a highlight through.</summary>
public interface IShortcutRows
{
    /// <summary>The row highlighted, else the one open in the pane; null for neither.</summary>
    ShortcutTarget? Current { get; }

    /// <summary>Highlights the row before or after the one highlighted, or the first when none is, and opens it when the pane is open.</summary>
    Task StepAsync(bool isUp);

    /// <summary>Highlights the row at the same height in the next or previous column that holds any.</summary>
    Task StepColumnAsync(bool isForward);

    /// <summary>Opens the highlighted row.</summary>
    Task OpenAsync();

    /// <summary>Moves the highlighted row one place up or down, or says that the person may not.</summary>
    Task MoveAsync(bool isUp);

    /// <summary>Highlights the task before or after the one highlighted and extends the Selection to it.</summary>
    Task SelectAsync(bool isUp);

    /// <summary>Runs the action of <paramref name="shortcut" /> on the row highlighted or open, in the pane when it asks for an answer, or says that the person may not.</summary>
    Task ActAsync(Shortcut shortcut);

    /// <summary>Runs <paramref name="action" /> on the task of the row highlighted or open, as <see cref="ActAsync(Shortcut)" /> does.</summary>
    Task ActAsync(TaskAction action);

    /// <summary>Copies the names and links of the selected tasks.</summary>
    Task CopyAsync();
}
