using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>A task a project's Timeline shows, with the subtasks one level down that can show under it: those the project does not list itself, and only open ones while it shows no others.</summary>
/// <param name="SubtaskCount">How many of them there are.</param>
/// <param name="Subtasks">Them, dated or not, in the task's own order, whether they are expanded or folded.</param>
public sealed record ParentTask(long TaskId, int SubtaskCount, bool IsExpanded, IReadOnlyList<TaskRow> Subtasks)
{
    /// <summary>The task with its subtasks expanded, or folded.</summary>
    public ParentTask Expanded(bool isExpanded) => this with { IsExpanded = isExpanded };

    /// <summary>The task with <paramref name="subtasks" /> in place of its own.</summary>
    public ParentTask Holding(IReadOnlyList<TaskRow> subtasks) => this with { SubtaskCount = subtasks.Count, Subtasks = subtasks };
}
