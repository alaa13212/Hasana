using Hasana.Domain.Tasks;

namespace Hasana.Application.Forms;

/// <summary>A task as a Form is filled in on it: its Requested date, and whether a Requester other than the sender settles that.</summary>
public readonly record struct FilledTask(DateOnly? RequestedDate, bool IsDateSettled)
{
    /// <summary>Whether sending lets more people read the task.</summary>
    public bool HasMoreReaders { get; init; }

    /// <summary><paramref name="task" /> as the person <paramref name="sending" /> names fills in a Form on it, and whether that lets more people read it.</summary>
    public static FilledTask From(TaskItem task, (long SenderId, bool HasMoreReaders) sending) =>
        new(task.RequestedDate, task.RequesterId is { } requesterId && requesterId != sending.SenderId) { HasMoreReaders = sending.HasMoreReaders };
}
