using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>
///     A task related to another as its pane lists it, named for removal by <c>LinkId</c>. A task the reader may not read has no id, name, status, date or assignee.
///     <c>CanRemove</c> is whether the reader may change either of the two tasks and read the other.
/// </summary>
public sealed record RelatedTaskView(
    long LinkId,
    long? Id,
    string? Name,
    WorkStatus? Status = null,
    string? StatusName = null,
    DateOnly? DueDate = null,
    PersonSummary? Assignee = null,
    bool CanRemove = false)
{
    /// <summary>Whether the reader may not read the task.</summary>
    public bool IsPrivate => Name is null;

    /// <summary>The task <paramref name="task" />, which needs its assignee loaded, linked by <paramref name="linkId" />.</summary>
    public static RelatedTaskView From(TaskItem task, long linkId) =>
        new(linkId, task.Id, task.Name, task.Status, task.PendingTypeName, task.DueDate, task.Assignee is null ? null : PersonSummary.From(task.Assignee));

    /// <summary>A task the reader may not read, linked by <paramref name="linkId" />.</summary>
    public static RelatedTaskView Hidden(long linkId, bool canRemove) => new(linkId, null, null, CanRemove: canRemove);
}
