namespace Hasana.Application.MyWork;

/// <summary>What moving a task in Your move asks: the task, and the task it goes before, null for the end.</summary>
public sealed class MoveMyTaskForm
{
    public long TaskId { get; set; }

    public long? BeforeTaskId { get; set; }
}
