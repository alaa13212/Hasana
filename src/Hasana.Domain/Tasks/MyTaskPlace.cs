using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>Where one person keeps a task on their My Tasks; a lower <see cref="Rank" /> stands higher in its group.</summary>
[PrimaryKey(nameof(PersonId), nameof(TaskId))]
[Index(nameof(TaskId))]
public sealed class MyTaskPlace
{
    /// <summary>How long a completed task stays on its assignee's My Tasks.</summary>
    public static readonly TimeSpan COMPLETED_SPAN = TimeSpan.FromDays(7);

    public long PersonId { get; set; }

    public long TaskId { get; set; }

    public long Rank { get; set; }

    /// <summary>Whether the task came back to the person, which it shows until they move it.</summary>
    public bool IsBack { get; set; }

    /// <summary>The person's own section the task is kept in; null for Recently assigned.</summary>
    public long? SectionId { get; set; }

    /// <summary>Whether the task has left the person's My Tasks since they put it in the section.</summary>
    public bool HasLeft { get; set; }

    public Person Person { get; set; } = null!;

    public MyTaskSection? Section { get; set; }

    public TaskItem Task { get; set; } = null!;

    /// <summary>The rank of what arrives on My Tasks at <paramref name="at" />, above everything that arrived earlier.</summary>
    public static long RankOf(DateTimeOffset at) => -at.UtcTicks;

    /// <summary>Puts the task in the section with <paramref name="sectionId" />, or in Recently assigned for null.</summary>
    public void PutIn(long? sectionId)
    {
        SectionId = sectionId;
        HasLeft = false;
    }

    /// <summary>Notes whether the task is on the person's My Tasks now: one that left and is there again goes to Recently assigned.</summary>
    public void NoteListed(bool isListed)
    {
        if (isListed && HasLeft)
            PutIn(null);
        else
            HasLeft = !isListed && SectionId is not null;
    }
}
