namespace Hasana.Application.Tasks;

/// <summary>What opening a task asks: the task, and the project it is opened from, if any.</summary>
public sealed class TaskPaneQuery
{
    public long TaskId { get; set; }

    public long? OpenedFromProjectId { get; set; }
}
