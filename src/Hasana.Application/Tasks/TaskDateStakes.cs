using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What a change of a task's dates reaches besides them.</summary>
public readonly record struct TaskDateStakes
{
    /// <summary>The date the Requester asked for; null for none.</summary>
    public DateOnly? RequestedDate { get; init; }

    /// <summary>Whether the task has a Requester other than the reader, who is told of a new Due date.</summary>
    public bool IsRequesterTold { get; init; }

    /// <summary>Whether the task has a Repeat, which clearing the Due date stops.</summary>
    public bool HasRepeat { get; init; }

    /// <summary>What a change of the dates of <paramref name="task" /> by the reader with <paramref name="readerId" /> reaches.</summary>
    public static TaskDateStakes From(TaskDetail task, long? readerId) => new()
    {
        RequestedDate = task.RequestedDate,
        IsRequesterTold = task.Requester is { } requester && requester.Id != readerId,
        HasRepeat = task.Repeat is not null,
    };

    /// <summary>What a change of the dates of <paramref name="task" /> by <paramref name="reader" /> reaches.</summary>
    public static TaskDateStakes From(OpenTask task, TaskChanger reader) => new()
    {
        RequestedDate = task.RequestedDate,
        IsRequesterTold = task.RequesterId is { } requesterId && !reader.Is(requesterId),
        HasRepeat = task.HasRepeat,
    };
}
