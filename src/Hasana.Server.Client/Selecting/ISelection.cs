using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Selecting;

/// <summary>The tasks the person has selected on the page, at most as many as a Selection holds; it says so when it stops there.</summary>
public interface ISelection
{
    /// <summary>Raised when other tasks are selected.</summary>
    event EventHandler? Changed;

    /// <summary>The ids of the selected tasks, each once, in the order they stand on the page.</summary>
    IReadOnlyList<long> TaskIds { get; }

    /// <summary>The renames of tasks made on this screen so far: another task after each new one, completed once all are saved or refused.</summary>
    Task Renames { get; }

    /// <summary>Whether dragging the task with <paramref name="taskId" /> drags the others selected with it.</summary>
    bool IsDraggedWith(long taskId);

    /// <summary>Runs <paramref name="save" />, which gives a task a new name, as one of <see cref="Renames" />.</summary>
    Task RenameAsync(Func<Task> save);

    /// <summary>Takes <paramref name="rows" /> as those that can be seen on <paramref name="page" />: tasks without a row leave the Selection, and another page ends it.</summary>
    void Show(object page, IReadOnlyList<ShortcutTarget> rows);

    /// <summary>Ends the Selection when <paramref name="page" /> goes, unless another took its place.</summary>
    void Leave(object page);

    /// <summary>Adds the task of a row, or takes it out.</summary>
    void Toggle(RowPick pick);

    /// <summary>Selects the tasks from the row picked last to this one, in place of the range selected before.</summary>
    void ExtendTo(RowPick pick);

    /// <summary>Adds the tasks that show in <paramref name="group" />.</summary>
    void SelectGroup(string group);

    /// <summary>Ends the Selection.</summary>
    void Clear();
}
