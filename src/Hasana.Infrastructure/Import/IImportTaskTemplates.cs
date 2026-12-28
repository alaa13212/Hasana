namespace Hasana.Infrastructure.Import;

/// <summary>Brings the task templates of crawled projects into Hasana.</summary>
internal interface IImportTaskTemplates
{
    /// <summary>
    ///     Adds the task templates that <paramref name="items" /> hold to the project of <paramref name="scope" />, each in one save with its files and what the Import report says of it, but for the
    ///     other projects that list its task; throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task AddAsync(BuildScope scope, StoredRawItems items, CancellationToken cancellationToken);

    /// <summary>
    ///     Lists the tasks of the templates the load with the id <paramref name="loadId" /> added in the other projects Asana lists them in, and reports those not in Hasana; run again, it adds nothing
    ///     twice. Throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task ListInProjectsAsync(long loadId, CancellationToken cancellationToken);
}
