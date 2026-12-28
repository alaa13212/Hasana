using Hasana.Application.Activity;
using Hasana.Application.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>Reads a goal's activity as the caller may see it.</summary>
internal interface IGoalActivityReader
{
    /// <summary>
    ///     The page of entries that <paramref name="query" /> asks for, newest first, of at most <paramref name="size" /> unless it is to reach back to a time; a connected item the caller may not read, or that is gone, goes without its
    ///     name.
    /// </summary>
    Task<ActivityPage<GoalActivityView>> ReadAsync(ActivityQuery query, int size, CancellationToken cancellationToken);
}
