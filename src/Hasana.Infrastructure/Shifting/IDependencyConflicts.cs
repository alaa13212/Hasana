using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>The dependencies between dated tasks and which of them are in conflict: those whose dates break them while both tasks are open.</summary>
internal interface IDependencyConflicts
{
    /// <summary>Those of <paramref name="links" /> whose two tasks have dates, by their tasks, each with whether it is in conflict.</summary>
    Task<IReadOnlyList<DependencyLine>> ReadLinesAsync(IQueryable<Dependency> links, CancellationToken cancellationToken);

    /// <summary>The open tasks with an assignee among those with <paramref name="taskIds" /> that a dependency they wait by leaves in conflict now.</summary>
    Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="link" /> is in conflict, by the dates of its tasks as they stand in the open change.</summary>
    Task<bool> IsInConflictAsync(Dependency link, CancellationToken cancellationToken);
}
