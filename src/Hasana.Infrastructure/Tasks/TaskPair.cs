namespace Hasana.Infrastructure.Tasks;

/// <summary>Two tasks to be related, by their ids.</summary>
internal readonly record struct TaskPair(long TaskId, long OtherId)
{
    /// <summary>The pair with the lower id first, the same whichever task named the other.</summary>
    public TaskPair Unordered() => TaskId < OtherId ? this : new TaskPair(OtherId, TaskId);
}
