using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A task another task is related to; a link of two tasks is two rows, one for each, so each lists the other.</summary>
[PrimaryKey(nameof(TaskId), nameof(RelatedId))]
[Index(nameof(RelatedId))]
public sealed class RelatedTask : ITaskScoped
{
    /// <summary>The most tasks one task is related to.</summary>
    public const int MAX_PER_TASK = 100;

    public long TaskId { get; set; }

    public long RelatedId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public TaskItem Related { get; set; } = null!;
}
