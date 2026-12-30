// ReSharper disable NotAccessedPositionalProperty.Global, UnusedAutoPropertyAccessor.Global -- only the comparison reads the day and the rights here; the cells take them from the calendar and TaskRowEditing.
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What a task's row in the List or card on the Board holds and offers: the task, whether the reader edits its project, and the day its dates are written on, null while that is not known.</summary>
public sealed record TaskRowInputs(TaskRow Task, bool CanEdit, DateOnly? Today)
{
    /// <summary>Whether the reader may complete the task.</summary>
    public bool CanComplete { get; init; }

    /// <summary>What shows of the task's Tags and Custom fields.</summary>
    public ShownColumns ShownColumns { get; init; } = ShownColumns.TAGS_ALONE;

    /// <summary>What the reader may change of the task from its row; null while that is not known, and on a card.</summary>
    public TaskRowRights? Rights { get; init; }

    /// <summary>What the subtasks under the row are read and shown for; null while they are folded.</summary>
    public ReadSource? Subtasks { get; init; }
}
