using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Which tasks are in conflict with the tasks they wait on.</summary>
internal interface IDependencyConflicts
{
    /// <summary>The open tasks with an assignee among those with <paramref name="taskIds" /> that overlap a task they wait on now, as their dependency's type ties them.</summary>
    Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);
}
