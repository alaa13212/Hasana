using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>Where one person keeps a task in Your move on their My Tasks; a lower <see cref="Rank" /> stands higher.</summary>
[PrimaryKey(nameof(PersonId), nameof(TaskId))]
[Index(nameof(TaskId))]
public sealed class MyTaskPlace
{
    public long PersonId { get; set; }

    public long TaskId { get; set; }

    public long Rank { get; set; }

    /// <summary>Whether the task came back to the person, which it shows until they move it.</summary>
    public bool IsBack { get; set; }

    /// <summary>The person's own section the task is kept in while it is their move; null for none, at the top of Your move.</summary>
    public long? SectionId { get; set; }

    public Person Person { get; set; } = null!;

    public MyTaskSection? Section { get; set; }

    public TaskItem Task { get; set; } = null!;

    /// <summary>The rank of what arrives in Your move at <paramref name="at" />, above everything that arrived earlier.</summary>
    public static long RankOf(DateTimeOffset at) => -at.UtcTicks;
}
