using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>
///     A task related to another as its pane lists it. A task the reader may not read has no name, status, date or assignee, and an id only
///     when the reader may change the task it is listed on, so they can take it off.
/// </summary>
public sealed record RelatedTaskView(
    long? Id,
    string? Name,
    WorkStatus? Status = null,
    string? StatusName = null,
    DateOnly? DueDate = null,
    PersonSummary? Assignee = null)
{
    /// <summary>Whether the reader may not read the task.</summary>
    public bool IsPrivate => Name is null;
}
