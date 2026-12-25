using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A sub-goal, as the page of a goal it sits under lists it.</summary>
/// <param name="Standing">How far the sub-goal is, whatever of it counts; null while it is nowhere.</param>
/// <param name="Counting">Whether the sub-goal counts towards the goal.</param>
public sealed record ConnectedGoalRow(GoalSummary Goal, int Weight, GoalStanding? Standing, GoalItemCounting Counting)
{
    /// <summary>Whether it does not count towards any goal until someone sets its weight.</summary>
    public bool IsKeptOutByWeight => Weight == GoalConnection.RELATED_WEIGHT;

    /// <summary>How many goals under the sub-goal the caller may read.</summary>
    public int SubgoalCount { get; init; }

    /// <summary>The row of <paramref name="connection" />, whose sub-goal <paramref name="readout" /> sums up.</summary>
    public static ConnectedGoalRow From(GoalConnection connection, ConnectedGoalReadout readout) => new(readout.Goal, connection.Weight, readout.Standing, readout.Counting) { SubgoalCount = readout.SubgoalCount };
}

/// <summary>What the row of a sub-goal adds to its connection: the goal in short, how far it is, whether it counts and how many goals under it the caller may read.</summary>
public readonly record struct ConnectedGoalReadout(GoalSummary Goal, GoalStanding? Standing, GoalItemCounting Counting, int SubgoalCount);
