using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Which tasks are in conflict with the tasks they wait on.</summary>
internal interface IDependencyConflicts
{
    /// <summary>The ids of the open ones of <paramref name="tasks" /> that overlap a task they wait on now, as their dependency's type ties them, whether or not anyone may read that task.</summary>
    Task<IReadOnlyList<long>> InConflictAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken);

    /// <summary>The open tasks with an assignee among those with <paramref name="taskIds" /> that overlap a task they wait on now, as their dependency's type ties them.</summary>
    Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Whether the blocked task of <paramref name="link" /> overlaps its blocking task, by their dates as they stand in the open change, as its type ties them.</summary>
    Task<bool> OverlapsAsync(Dependency link, CancellationToken cancellationToken);
}
