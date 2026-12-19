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
}
