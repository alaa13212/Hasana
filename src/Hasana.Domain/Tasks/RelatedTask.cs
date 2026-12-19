using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A link from one task to another; two related tasks have one row each.</summary>
[PrimaryKey(nameof(TaskId), nameof(RelatedId))]
[Index(nameof(RelatedId))]
[Index(nameof(Id), IsUnique = true)]
public sealed class RelatedTask : ITaskScoped
{
    /// <summary>The most tasks one task is related to.</summary>
    public const int MAX_PER_TASK = 100;

    /// <summary>The identity of the row, which names it where the task it links to may not be named.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    public long TaskId { get; set; }

    public long RelatedId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public TaskItem Related { get; set; } = null!;
}
