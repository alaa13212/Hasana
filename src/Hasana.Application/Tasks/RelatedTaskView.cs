using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>
///     A task related to another as its pane lists it, named for removal by <c>LinkId</c>. A task the reader may not read has no id, name, status, dates or assignee.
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
    bool CanRemove = false,
    DateOnly? StartDate = null,
    bool IsLate = false)
{
    /// <summary>Whether the reader may not read the task.</summary>
    public bool IsPrivate => Name is null;

    /// <summary>The task <paramref name="other" /> being related, by a link told from the others by <paramref name="linkId" />, which is below zero.</summary>
    public static RelatedTaskView BeingAdded(long linkId, SearchSuggestion other) => new(linkId, other.Id, other.Name, WorkStatus.ToDo);

    /// <summary>The task <paramref name="task" />, which needs its assignee loaded, related through <paramref name="link" />.</summary>
    public static RelatedTaskView From(TaskItem task, RelatedTaskLink link) =>
        new(link.Id, task.Id, task.Name, task.Status, task.PendingTypeName, task.DueDate, task.Assignee is null ? null : PersonSummary.From(task.Assignee), link.CanRemove,
            task.StartDate, link.IsLate);

    /// <summary>A task the reader may not read, related through <paramref name="link" />.</summary>
    public static RelatedTaskView Hidden(RelatedTaskLink link) => new(link.Id, null, null, CanRemove: link.CanRemove);
}
