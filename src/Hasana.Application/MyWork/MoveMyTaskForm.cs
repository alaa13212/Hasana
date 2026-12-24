namespace Hasana.Application.MyWork;

/// <summary>
///     What moving a task that is one's move asks: the task, the task it goes before (null for the end of the group it goes to), and
///     the person's own section it goes into (null for Recently assigned).
/// </summary>
public sealed class MoveMyTaskForm
{
    public long TaskId { get; set; }

    public long? BeforeTaskId { get; set; }

    public long? SectionId { get; set; }
}
