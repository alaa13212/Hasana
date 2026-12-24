using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A sub-goal, as the page of a goal it sits under lists it.</summary>
public sealed record ConnectedGoalRow(GoalSummary Goal, int Weight)
{
    /// <summary>The row of <paramref name="connection" />, whose sub-goal <paramref name="goal" /> sums up.</summary>
    public static ConnectedGoalRow From(GoalConnection connection, GoalSummary goal) => new(goal, connection.Weight);
}
