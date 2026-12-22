namespace Hasana.Infrastructure.Import;

/// <summary>Makes the dependencies of the tasks a load brought in, once it has brought in all its projects.</summary>
internal interface IImportDependencies
{
    /// <summary>
    ///     Links the two tasks of each dependency kept for the load with the id <paramref name="loadId" />, moving no dates, telling nobody and recording nothing in their activity, and lists in the Import
    ///     report each one it drops: those the load did not bring both tasks of, those with a deleted task, and those the rules for dependencies refuse. One run again goes on where it broke off; throws
    ///     <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task MakeAsync(long loadId, CancellationToken cancellationToken);
}
