namespace Hasana.Infrastructure.Dependencies;

/// <summary>What the dependencies of all tasks together allow, and what becomes of them when tasks go.</summary>
internal interface IDependencyLinks
{
    /// <summary>Whether a dependency of <paramref name="blockedTaskId" /> on <paramref name="blockingTaskId" /> would make a task wait on itself, directly or through others; within an open change, which it holds apart from the others that add dependencies.</summary>
    Task<bool> WouldCircleAsync(long blockingTaskId, long blockedTaskId, CancellationToken cancellationToken);

    /// <summary>How many dependencies the task has, as blocked and as blocking task together.</summary>
    Task<int> CountOfAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Removes every dependency of the tasks for good, within an open change holding them.</summary>
    Task RemoveOfAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>Gives <paramref name="toTaskId" /> the dependencies of <paramref name="fromTaskId" />, dropping those that would link a task to itself, repeat one it has, make a circle or pass the limit, within an open change holding both.</summary>
    Task MoveAsync(long fromTaskId, long toTaskId, CancellationToken cancellationToken);
}
