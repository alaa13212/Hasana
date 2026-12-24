using Hasana.Application.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>Reads a goal's activity as the caller may see it.</summary>
internal interface IGoalActivityReader
{
    /// <summary>
    ///     The activity of the goal with <paramref name="goalId" />, newest first, the latest <paramref name="count" /> entries or every one when it is null; a connected
    ///     item the caller may not read, or that is gone, goes without its name.
    /// </summary>
    Task<IReadOnlyList<GoalActivityView>> ReadAsync(long goalId, int? count, CancellationToken cancellationToken);
}
