using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as its pane shows it, with the description as sanitised HTML and the subtasks in order.</summary>
/// <param name="ParentId">The id of the task this is a subtask of; null for a task in a project's list.</param>
/// <param name="CanEdit">Whether the caller works on the owning team's projects.</param>
public sealed record TaskDetail(
    long Id,
    long ProjectId,
    string ProjectName,
    long? ParentId,
    string Name,
    string Description,
    WorkStatus Status,
    bool CanEdit,
    IReadOnlyList<TaskRow> Subtasks);
