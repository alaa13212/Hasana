using Hasana.Domain.Tasks;

namespace Hasana.Application.Forms;

/// <summary>A task as a Form is filled in on it: its Requested date, and whether a Requester other than the sender settles that.</summary>
public readonly record struct FilledTask(DateOnly? RequestedDate, bool IsDateSettled)
{
    /// <summary>Whether sending lets more people read the task or its subtasks.</summary>
    public bool HasMoreReaders { get; init; }

    /// <summary><paramref name="task" /> as the sender of <paramref name="readout" /> fills in a Form on it.</summary>
    public static FilledTask From(TaskItem task, FilledTaskReadout readout) =>
        new(task.RequestedDate, task.RequesterId is { } requesterId && requesterId != readout.SenderId) { HasMoreReaders = readout.HasMoreReaders };

    /// <summary>This task, once the sender was told that sending lets more people read it.</summary>
    public FilledTask WithMoreReaders() => this with { HasMoreReaders = true };
}
