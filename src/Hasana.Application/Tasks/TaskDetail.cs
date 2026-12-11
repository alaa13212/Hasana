using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as its pane shows it, with the description as Markdown and as HTML, and the subtasks in order.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects.</param>
/// <param name="Assignee">The person the task is assigned to; null while unassigned.</param>
public sealed record TaskDetail(
    long Id,
    long ProjectId,
    string ProjectName,
    long? ParentId,
    string Name,
    string Description,
    string DescriptionHtml,
    WorkStatus Status,
    bool CanEdit,
    IReadOnlyList<TaskRow> Subtasks,
    PersonSummary? Assignee,
    bool CanAssign);
