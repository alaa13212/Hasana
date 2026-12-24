namespace Hasana.Application.MyWork;

/// <summary>
///     What moving a task on one's own My Tasks asks: the task, the task it goes before (null for the end of the group it goes to), and
///     the person's own section it goes into (null for Recently assigned). It stands among the tasks of the group that are the person's
///     move, or that wait on others, as it does itself.
/// </summary>
public sealed class MoveMyTaskForm
{
    public long TaskId { get; set; }

    public long? BeforeTaskId { get; set; }

    public long? SectionId { get; set; }

    /// <summary>Whether the task goes on top of the group instead of before <see cref="BeforeTaskId" />.</summary>
    public bool IsOnTop { get; set; }
}
