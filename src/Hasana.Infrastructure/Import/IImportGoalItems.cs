namespace Hasana.Infrastructure.Import;

/// <summary>Connects an imported goal to what it was connected to in Asana.</summary>
internal interface IImportGoalItems
{
    /// <summary>
    ///     Connects the saved goal of <paramref name="arrival" /> to the sub-goals, projects and portfolios its load brought in before it, in Asana's order, with their weights in proportion and those that
    ///     counted for nothing there as related work, recording nothing in its activity. Everything else goes into its report, with the goal's figures there and here when it lost some of what it counts.
    /// </summary>
    Task ConnectAsync(ImportedGoal arrival, CancellationToken cancellationToken);
}
