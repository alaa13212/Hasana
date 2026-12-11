namespace Hasana.Application.Tasks;

/// <summary>What moving a task within a project asks: the task, the project, the section it goes to and its place there.</summary>
public sealed class MoveTaskForm
{
    public long TaskId { get; set; }

    public long ProjectId { get; set; }

    /// <summary>The id of the section the task goes to; null for no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>The place among the section's other tasks, counting from 1; a place past the last puts the task last.</summary>
    public int Position { get; set; } = 1;
}
