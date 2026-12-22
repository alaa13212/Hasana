namespace Hasana.Application.Projects;

/// <summary>What expanding or folding a task's subtasks on a project's Timeline for everyone asks.</summary>
public sealed class ExpandSubtasksForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the task whose subtasks they are, which the project lists.</summary>
    public long TaskId { get; set; }

    public bool IsExpanded { get; set; }
}
