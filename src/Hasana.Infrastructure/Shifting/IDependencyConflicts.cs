using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Which dependencies the dates of their tasks break.</summary>
internal interface IDependencyConflicts
{
    /// <summary>Those of <paramref name="links" /> whose two tasks have dates, each in conflict while both tasks are open and the blocked one overlaps the blocking one, as the type ties them.</summary>
    Task<IReadOnlyList<DependencyLine>> ReadLinesAsync(IQueryable<Dependency> links, CancellationToken cancellationToken);

    /// <summary>The open tasks with an assignee among those with <paramref name="taskIds" /> that overlap a task they wait on now, as their dependency's type ties them.</summary>
    Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Whether the blocked task of <paramref name="link" /> overlaps its blocking task, by their dates as they stand in the open change, as its type ties them.</summary>
    Task<bool> OverlapsAsync(Dependency link, CancellationToken cancellationToken);
}
