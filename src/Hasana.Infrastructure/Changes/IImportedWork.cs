namespace Hasana.Infrastructure.Changes;

/// <summary>Adds what a load of the Raw crawl builds to Hasana, and removes exactly what a load added.</summary>
internal interface IImportedWork
{
    /// <summary>
    ///     Saves new rows of the load with the id <paramref name="loadId" /> with everything attached to them, then forgets them, so a load of any size holds a
    ///     batch at a time; throws <see cref="Import.ImportEndedException" /> unless the load is running.
    /// </summary>
    Task AddAsync(long loadId, IReadOnlyList<object> rows, CancellationToken cancellationToken);

    /// <summary>Removes the projects, tasks and tags of <paramref name="removal" /> with all that belongs to them and queues the release of their files.</summary>
    Task RemoveAsync(ImportRemoval removal, CancellationToken cancellationToken);
}
