using Hasana.Application.Refusals;

namespace Hasana.Application.LiveUpdates;

/// <summary>Checks whether the caller may watch an item, by whether they may read it.</summary>
public interface IWatchRights
{
    /// <summary>Refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read the task with <paramref name="taskId" />.</summary>
    Task RequireTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.UnknownProject" /> unless the caller may read the project with <paramref name="projectId" />.</summary>
    Task RequireProjectAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Those of <paramref name="items" />, each <see cref="LiveItem.IsWatchedInLists" />, that <see cref="RequireTaskAsync" /> and
    ///     <see cref="RequireProjectAsync" /> do not refuse, in the same queries however many there are.
    /// </summary>
    Task<IReadOnlySet<LiveItem>> WatchableAmongAsync(IReadOnlyCollection<LiveItem> items, CancellationToken cancellationToken);
}
