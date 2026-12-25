using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Selecting;

/// <summary>The tasks, or rows of the Inbox, that the person has selected on the page, at most as many as a Selection holds; it says so when it stops there.</summary>
public interface ISelection
{
    /// <summary>Raised when other rows are selected.</summary>
    event EventHandler? Changed;

    /// <summary>The selected rows, one for each task, in the order they stand on the page.</summary>
    IReadOnlyList<ShortcutTarget> Rows { get; }

    /// <summary>The ids of the selected tasks, each once, in the order they stand on the page; none while rows of the Inbox are selected.</summary>
    IReadOnlyList<long> TaskIds { get; }

    /// <summary>The renames of tasks made on this screen so far: another task after each new one, completed once all are saved or refused.</summary>
    Task Renames { get; }

    /// <summary>The ids of the tasks that dragging or moving the one with <paramref name="taskId" /> moves: all that are selected when it is one of them, else it alone.</summary>
    IReadOnlyList<long> MovingWith(long taskId);

    /// <summary>Whether <paramref name="row" /> shows what is selected.</summary>
    bool Has(ShortcutTarget row);

    /// <summary>Runs <paramref name="save" />, which gives a task a new name, as one of <see cref="Renames" />.</summary>
    Task RenameAsync(Func<Task> save);

    /// <summary>Takes <paramref name="rows" /> as those that can be seen on <paramref name="page" />: what has no row any more leaves the Selection, and another page ends it.</summary>
    void Show(object page, IReadOnlyList<ShortcutTarget> rows);

    /// <summary>Ends the Selection when <paramref name="page" /> goes, unless another took its place.</summary>
    void Leave(object page);

    /// <summary>Adds a row, or takes it out.</summary>
    void Toggle(RowPick pick);

    /// <summary>Selects the rows from the one picked last to this one, in place of the range selected before.</summary>
    void ExtendTo(RowPick pick);

    /// <summary>Adds the tasks that show in <paramref name="group" />.</summary>
    void SelectGroup(string group);

    /// <summary>Ends the Selection.</summary>
    void Clear();
}
