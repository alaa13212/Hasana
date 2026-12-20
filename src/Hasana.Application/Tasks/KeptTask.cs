using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>
///     A dependent task a shift left in conflict with its dates as they were, and why; <c>TaskId</c> and <c>Name</c> are null when the caller may not read
///     it, shown as Private task.
/// </summary>
public sealed record KeptTask(long? TaskId, string? Name, ShiftKeptReason Reason)
{
    /// <summary>The kept <paramref name="task" />, which the caller may read.</summary>
    public static KeptTask From(TaskItem task, ShiftKeptReason reason) => new(task.Id, task.Name, reason);

    /// <summary>A kept task the caller may not read, unnamed.</summary>
    public static KeptTask Unreadable(ShiftKeptReason reason) => new(null, null, reason);
}
