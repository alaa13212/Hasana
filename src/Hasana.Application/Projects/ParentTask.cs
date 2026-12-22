using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>A dated task a project's Timeline shows, with the subtasks one level down that can show under it: those the project does not list itself, and only open ones while it shows no others.</summary>
/// <param name="SubtaskCount">How many of them there are.</param>
/// <param name="Subtasks">Them, dated or not, in the task's own order; empty while they are folded.</param>
public sealed record ParentTask(long TaskId, int SubtaskCount, bool IsExpanded, IReadOnlyList<TaskRow> Subtasks);
