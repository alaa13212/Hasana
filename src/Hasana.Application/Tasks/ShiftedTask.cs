using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A dependent task a shift moved, which the caller may read, with its dates before and after.</summary>
public sealed record ShiftedTask(long TaskId, string Name, DateMove Due, DateMove Start)
{
    /// <summary>The shifted <paramref name="task" /> with the moves <paramref name="change" /> made.</summary>
    public static ShiftedTask From(TaskItem task, DueDateChange change) => new(task.Id, task.Name, new DateMove(change.From, change.To), change.Start);
}
