namespace Hasana.Server.Client.Shortcuts;

/// <summary>The rows on the screen that Shortcuts move a highlight through.</summary>
public interface IShortcutRows
{
    /// <summary>The row highlighted, else the one open in the pane; null for neither.</summary>
    ShortcutTarget? Current { get; }

    /// <summary>What Shortcuts and the Command palette act on in place of one row; null while nothing is selected, or only the task they act on anyway.</summary>
    ISelectedRows? Selected { get; }

    /// <summary>Highlights the row before or after the one highlighted, or the first when none is, and opens it when the pane is open.</summary>
    Task StepAsync(bool isUp);

    /// <summary>Highlights the row at the same height in the next or previous column that holds any.</summary>
    Task StepColumnAsync(bool isForward);

    /// <summary>Opens the highlighted row.</summary>
    Task OpenAsync();

    /// <summary>Moves the highlighted row, or all that are selected together, one place up or down, or says that the person may not.</summary>
    Task MoveAsync(bool isUp);

    /// <summary>Highlights the row before or after the one highlighted that can be selected and extends the Selection to it.</summary>
    Task SelectAsync(bool isUp);

    /// <summary>Runs the action of <paramref name="shortcut" /> on <see cref="Selected" />, else on the row highlighted or open, in the pane when it asks for an answer, or says that the person may not.</summary>
    Task ActAsync(Shortcut shortcut);

    /// <summary>Runs <paramref name="action" /> on the task of the row highlighted or open, as <see cref="ActAsync(Shortcut)" /> does while nothing is selected; <paramref name="known" /> is how the task was just read to stand, null to read it first.</summary>
    Task ActAsync(TaskAction action, TaskStanding? known);

    /// <summary>Copies the names and links of the selected tasks.</summary>
    Task CopyAsync();
}
