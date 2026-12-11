using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A tag on a task.</summary>
[PrimaryKey(nameof(TaskId), nameof(TagId))]
[Index(nameof(TagId))]
public sealed class TaskTag : ITaskScoped
{
    public long TaskId { get; set; }

    public long TagId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Tag Tag { get; set; } = null!;
}
