namespace Hasana.Application.Tasks;

/// <summary>What reading a task's tag choices asks: the task, and the project it was opened from, if any.</summary>
public sealed class TaskTagQuery
{
    public long TaskId { get; set; }

    public long? OpenedFromProjectId { get; set; }
}
