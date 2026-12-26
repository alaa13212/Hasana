using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>The dependencies of a task: the tasks it waits on, those waiting on it, and how many of the tasks it waits on by finish to start are still open.</summary>
public sealed record TaskDependencies(IReadOnlyList<DependencyView> BlockingTasks, IReadOnlyList<DependencyView> BlockedTasks, int OpenBlockingCount)
{
    /// <summary>A task with no dependencies.</summary>
    public static TaskDependencies None { get; } = new([], [], 0);

    /// <summary>These dependencies with <paramref name="change" /> made to those on the side <paramref name="direction" />.</summary>
    public TaskDependencies Changing(DependencyDirection direction, Func<IReadOnlyList<DependencyView>, IEnumerable<DependencyView>> change)
    {
        if (direction == DependencyDirection.Blocking)
            return this with { BlockedTasks = change(BlockedTasks).ToList() };

        IReadOnlyList<DependencyView> blocking = change(BlockingTasks).ToList();
        return this with { BlockingTasks = blocking, OpenBlockingCount = blocking.Count(view => view is { IsOpen: true, Type: DependencyType.FinishToStart }) };
    }
}
