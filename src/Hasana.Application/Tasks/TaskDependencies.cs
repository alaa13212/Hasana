namespace Hasana.Application.Tasks;

/// <summary>The dependencies of a task: the tasks it waits on, those waiting on it, and how many of the tasks it waits on by finish to start are still open.</summary>
public sealed record TaskDependencies(IReadOnlyList<DependencyView> BlockingTasks, IReadOnlyList<DependencyView> BlockedTasks, int OpenBlockingCount)
{
    /// <summary>A task with no dependencies.</summary>
    public static TaskDependencies None { get; } = new([], [], 0);
}
