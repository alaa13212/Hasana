using Hasana.Application.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>Reads the lists of goals.</summary>
internal interface IGoalListReader
{
    /// <summary>The list <paramref name="query" /> asks for as it stands on <paramref name="today" />.</summary>
    Task<GoalList> ReadAsync(GoalsQuery query, DateOnly today, CancellationToken cancellationToken);
}
