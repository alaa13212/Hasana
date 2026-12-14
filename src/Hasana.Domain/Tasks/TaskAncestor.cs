using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A task above a subtask, at any depth: its parent, its parent's parent and on.</summary>
[PrimaryKey(nameof(TaskId), nameof(AncestorId))]
[Index(nameof(AncestorId))]
public sealed class TaskAncestor : IWorkRecord
{
    public long TaskId { get; set; }

    public long AncestorId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public TaskItem Ancestor { get; set; } = null!;
}
