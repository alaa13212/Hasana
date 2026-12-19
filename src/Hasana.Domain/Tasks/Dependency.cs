using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A link saying the blocked task waits on the blocking task, in the way its type says.</summary>
[PrimaryKey(nameof(BlockingTaskId), nameof(BlockedTaskId))]
[Index(nameof(BlockedTaskId))]
public sealed class Dependency : IWorkRecord
{
    /// <summary>The most links, as blocked and as blocking task together, one task has.</summary>
    public const int MAX_PER_TASK = 30;

    /// <summary>Whether the link makes the blocked task wait now: finish to start, its blocking task still open.</summary>
    public static readonly Expression<Func<Dependency, bool>> IS_HOLDING = link =>
        link.Type == DependencyType.FinishToStart && link.BlockingTask.ClosedAt == null;

    public long BlockingTaskId { get; set; }

    public long BlockedTaskId { get; set; }

    public DependencyType Type { get; set; }

    public TaskItem BlockingTask { get; set; } = null!;

    public TaskItem BlockedTask { get; set; } = null!;

    /// <summary>Whether the link makes the blocked task wait until the blocking task is closed.</summary>
    public bool IsFinishToStart => Type == DependencyType.FinishToStart;
}
