namespace Hasana.Infrastructure.Import;

/// <summary>Adds the listed tasks of a crawled project, with their subtasks and everything on them, to the project made for it.</summary>
internal interface IImportTasks
{
    /// <summary>
    ///     Adds the tasks of <paramref name="batch" />, in one save. A task already in Hasana from another project is only listed in this one, with its values of this project's custom fields;
    ///     throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task AddAsync(ImportBatch batch, CancellationToken cancellationToken);
}
