namespace Hasana.Infrastructure.Import;

/// <summary>Gives the milestones a load made tasks of a Backlog to the Delivery projects of the load that list them too.</summary>
internal interface IImportMilestones
{
    /// <summary>
    ///     Has each Asana milestone that a Backlog of the load with the id <paramref name="loadId" /> owns belong to the first Delivery project of the load that lists it too, as a Milestone of its team, with its
    ///     subtasks, lists in the Import report the Start dates they drop, and takes every milestone the load holds as one off it; throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task SettleAsync(long loadId, CancellationToken cancellationToken);
}
