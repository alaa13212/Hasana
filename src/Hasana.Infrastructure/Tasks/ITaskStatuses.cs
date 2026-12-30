using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Gives tasks a status by hand and records what lets the change be undone, within the open change.</summary>
internal interface ITaskStatuses
{
    /// <summary>Makes <paramref name="change" />, which the caller has checked, with its history and notices, and answers what undoes it.</summary>
    Task<StatusChangeResult> SetByHandAsync(StatusByHand change, CancellationToken cancellationToken);

    /// <summary>How many subtasks at any depth of the tasks with <paramref name="taskIds" /> are open, each counted once.</summary>
    Task<int> CountOpenSubtasksAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);
}
