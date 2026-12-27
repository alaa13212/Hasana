using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;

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

    /// <summary>Whether the row shows an item of the Inbox, or an Inbox group folded in one, which can then be selected to put it away.</summary>
    public bool IsItem { get; init; }

    public bool IsSelectable => IsTask || IsItem;

    /// <summary>What a Selection knows the row by, the same for two rows of one task; null for one that can't be selected.</summary>
    public string? SelectionKey => IsTask ? Id.ToInvariantString() : IsItem ? ElementId : null;

    /// <summary>The id of the task the row is about, which Shortcuts act on; null for a row about none.</summary>
    public long? TaskId { get => field ?? (IsTask ? Id : null); init; }

    /// <summary>The name of the task the row is about, which the row's menu shows before the task is read; null for a row that does not tell it.</summary>
    public string? Name { get; init; }

    /// <summary>What the row tells of its task now, which is acted on by that before it is read; null for a row that tells too little.</summary>
    public ToldTask? Told => Tell?.Invoke();

    /// <summary>Tells <see cref="Told" /> as it is when asked, which the rights to the row's task join once they are read; null for a row that never tells.</summary>
    public Func<ToldTask?>? Tell { private get; init; }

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
