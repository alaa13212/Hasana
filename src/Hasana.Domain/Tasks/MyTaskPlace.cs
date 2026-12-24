using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>Where one person keeps a task on their My Tasks; a lower <see cref="Rank" /> stands higher in its group.</summary>
[PrimaryKey(nameof(PersonId), nameof(TaskId))]
[Index(nameof(TaskId))]
public sealed class MyTaskPlace
{
    /// <summary>How long a completed task stays on its assignee's My Tasks and page.</summary>
    public static readonly TimeSpan COMPLETED_SPAN = TimeSpan.FromDays(7);

    public long PersonId { get; set; }

    public long TaskId { get; set; }

    public long Rank { get; set; }

    /// <summary>Whether the task came back to the person, which it shows until they move it.</summary>
    public bool IsBack { get; set; }

    /// <summary>The person's own section the task is kept in; null for Recently assigned, where the tasks of a removed section show too.</summary>
    public long? SectionId { get; set; }

    /// <summary>Whether the task has left the person's My Tasks since they put it in the section.</summary>
    public bool HasLeft { get; set; }

    /// <summary>The token that undoes the change the task left by; null when it has not left or that change offers no Undo.</summary>
    public Guid? LeftByToken { get; set; }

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
        LeftByToken = null;
    }

    /// <summary>Notes that the task is on the person's My Tasks now: one that left goes to Recently assigned.</summary>
    public void NoteListed()
    {
        if (HasLeft)
            PutIn(null);
    }

    /// <summary>Notes that the task is off the person's My Tasks now, by a change that <paramref name="undoToken" /> undoes, or null for none.</summary>
    public void NoteLeft(Guid? undoToken)
    {
        if (HasLeft || SectionId is null)
            return;

        HasLeft = true;
        LeftByToken = undoToken;
    }
}
