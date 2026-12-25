namespace Hasana.Infrastructure.Import;

/// <summary>Brings one crawled goal into Hasana.</summary>
internal interface IGoalLoader
{
    /// <summary>
    ///     Adds a goal for the crawled goal, stamped with the load, with its Goal period, measure and value, description, Goal owner and, when it is private, Goal members, telling nobody; what it loses
    ///     goes into the Import report. Throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task LoadAsync(GoalLoad load, CancellationToken cancellationToken);
}
