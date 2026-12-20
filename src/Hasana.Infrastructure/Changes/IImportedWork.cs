using Hasana.Domain;

namespace Hasana.Infrastructure.Changes;

/// <summary>Adds what a load of the Raw crawl builds to Hasana, and removes exactly what a load added.</summary>
internal interface IImportedWork
{
    /// <summary>
    ///     Saves new rows of the load with the id <paramref name="loadId" /> with everything attached to them, queues the malware scan of each file still to be scanned in the same
    ///     transaction, then forgets what the context tracked; throws <see cref="Import.ImportEndedException" /> unless the load is running.
    /// </summary>
    Task AddAsync(long loadId, IReadOnlyList<IWorkRecord> rows, CancellationToken cancellationToken);

    /// <summary>
    ///     Runs <paramref name="decide" /> on <paramref name="tasks" />, holding them, and saves what it changed, again after a lost race, then forgets what the context tracked;
    ///     throws <see cref="Import.ImportEndedException" /> unless their load is running.
    /// </summary>
    Task ChangeTasksAsync(ImportedTasks tasks, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     Holds the tasks with the ids <paramref name="taskIds" />, which may come from any load, until the open change of <see cref="ChangeTasksAsync" /> ends, as a change of
    ///     them through <see cref="IWorkChanges" /> holds them.
    /// </summary>
    Task HoldTasksAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes the projects, tasks and tags of <paramref name="removal" /> with all that belongs to them and queues the release of their files in the same transaction, in pages.
    ///     The context forgets everything it tracked, so a caller reads again what it still needs.
    /// </summary>
    Task RemoveAsync(ImportRemoval removal, CancellationToken cancellationToken);
}
