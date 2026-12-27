namespace Hasana.Server.Client.Shortcuts;

/// <summary>The rows on the screen that Shortcuts move a highlight through.</summary>
public interface IShortcutRows : IMenuRows
{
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

    /// <summary>Copies the names and links of the selected tasks.</summary>
    Task CopyAsync();
}
