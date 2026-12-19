using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A link saying the blocked task waits on the blocking task, in the way its type says.</summary>
[PrimaryKey(nameof(BlockingTaskId), nameof(BlockedTaskId))]
[Index(nameof(BlockedTaskId))]
public sealed class Dependency : IWorkRecord
{
    /// <summary>The most links, as blocked and as blocking task together, one task has.</summary>
    public const int MAX_PER_TASK = 30;

    public long BlockingTaskId { get; set; }

    public long BlockedTaskId { get; set; }

    public DependencyType Type { get; set; }

    public TaskItem BlockingTask { get; set; } = null!;

    public TaskItem BlockedTask { get; set; } = null!;

    /// <summary>Whether the link makes the blocked task wait until the blocking task is closed.</summary>
    public bool IsFinishToStart => Type == DependencyType.FinishToStart;
}
