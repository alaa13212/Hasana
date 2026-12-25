namespace Hasana.Server.Client.Shortcuts;

/// <summary>A row or card that Shortcuts highlight, open and move: the id of its element, the id of what it shows and what opens it.</summary>
public sealed record ShortcutTarget(string ElementId, long Id, Func<Task> OpenAsync)
{
    /// <summary>Whether what the row shows is open in the pane.</summary>
    public bool IsOpen { get; init; }

    /// <summary>Whether the row opens in the pane beside the list rather than on a page of its own.</summary>
    public bool IsOpenedBeside { get; init; } = true;

    /// <summary>Whether the row shows a task, which can then be selected.</summary>
    public bool IsTask { get; init; }

    /// <summary>The id of the task the row is about, which Shortcuts act on; null for a row about none.</summary>
    public long? TaskId { get => field ?? (IsTask ? Id : null); init; }

    /// <summary>The actions of the row itself, whatever its task allows.</summary>
    public IReadOnlyList<RowAction> Actions { get; init; } = [];

    /// <summary>What tells the row's section from the others for selecting all its tasks; null for rows in none.</summary>
    public string? Group { get; init; }

    /// <summary>What tells the row's column from the others; null for rows in no columns.</summary>
    public string? Column { get; init; }

    /// <summary>Whether the person may move the row to another place in the list.</summary>
    public bool CanMove { get; init; }

    /// <summary>What to say when the person tries to move a row they may not; null for the common words.</summary>
    public string? WhyFixed { get; init; }
}
