using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the tasks Recorded decisions link as a reader sees them: a task merged as a duplicate as the task it merged into, and a deleted one as deleted.</summary>
internal interface IRecordedDecisionTasks
{
    /// <summary>Reads each of <paramref name="taskIds" /> as the <paramref name="scope" /> sees it.</summary>
    Task<LinkedTasks> ReadAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>The ids of the tasks merged into the task with <paramref name="taskId" />, and into those in turn.</summary>
    Task<IReadOnlyList<long>> MergedIntoAsync(long taskId, CancellationToken cancellationToken);
}
