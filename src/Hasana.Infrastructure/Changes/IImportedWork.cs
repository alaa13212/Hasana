namespace Hasana.Infrastructure.Changes;

/// <summary>Adds what a load of the Raw crawl builds to Hasana, and removes exactly what a load added.</summary>
internal interface IImportedWork
{
    /// <summary>
    ///     Saves the new rows of <paramref name="addition" /> with everything attached to them, what the Import report says of them and their dependencies still to be made, queues the malware scan of each file still to be scanned in the same
    ///     transaction, then forgets what the context tracked; throws <see cref="Import.ImportEndedException" /> unless the load is running.
    /// </summary>
    Task AddAsync(ImportAddition addition, CancellationToken cancellationToken);

    /// <summary>
    ///     Runs <paramref name="decide" /> on <paramref name="tasks" />, holding them, and saves what it changed, again after a lost race, then forgets what the context tracked;
    ///     throws <see cref="Import.ImportEndedException" /> unless their load is running.
    /// </summary>
    Task ChangeTasksAsync(ImportedTasks tasks, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeTasksAsync" />, on <paramref name="projects" />, their Status updates and their Task templates.</summary>
    Task ChangeProjectsAsync(ImportedProjects projects, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeTasksAsync" />, on <paramref name="goals" /> and their Status updates.</summary>
    Task ChangeGoalsAsync(ImportedGoals goals, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     Holds the tasks with the ids <paramref name="taskIds" />, which may come from any load, until the open change of <see cref="ChangeTasksAsync" /> ends, as a change of
    ///     them through <see cref="IWorkChanges" /> holds them.
    /// </summary>
    Task HoldTasksAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes the projects, portfolios, goals, tasks, tags, dependencies still to be made and Import report entries of <paramref name="removal" /> with all that belongs to them and queues the release of their files in the same transaction, in pages.
    ///     The context forgets everything it tracked, so a caller reads again what it still needs.
    /// </summary>
    Task RemoveAsync(ImportRemoval removal, CancellationToken cancellationToken);
}
