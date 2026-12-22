using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Which tasks are in conflict with the tasks they wait on.</summary>
internal interface IDependencyConflicts
{
    /// <summary>The ids of the open ones of <paramref name="tasks" /> that overlap an open task they wait on now, as their dependency's type ties them, among those <paramref name="scope" /> reads.</summary>
    Task<IReadOnlyList<long>> InConflictAsync(IQueryable<TaskItem> tasks, ReadScope scope, CancellationToken cancellationToken);

    /// <summary>The open tasks with an assignee among those with <paramref name="taskIds" /> that overlap a task they wait on now, as their dependency's type ties them.</summary>
    Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Whether the blocked task of <paramref name="link" /> overlaps its blocking task, by their dates as they stand in the open change, as its type ties them.</summary>
    Task<bool> OverlapsAsync(Dependency link, CancellationToken cancellationToken);
}
