using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads what the caller may do to tasks from their rows in a list.</summary>
internal interface ITaskRowRightsReader
{
    /// <summary>What the caller may do to each of the tasks with <paramref name="taskIds" /> that they may read.</summary>
    Task<IReadOnlyList<TaskRowRights>> ReadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
