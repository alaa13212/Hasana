using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A sub-goal, as the page of a goal it sits under lists it.</summary>
/// <param name="Standing">How far the sub-goal is, whatever of it counts; null while it is nowhere.</param>
/// <param name="Counting">Whether the sub-goal counts towards the goal.</param>
public sealed record ConnectedGoalRow(GoalSummary Goal, int Weight, GoalStanding? Standing, GoalItemCounting Counting)
{
    /// <summary>Whether it does not count towards any goal until someone sets its weight.</summary>
    public bool IsKeptOutByWeight => Weight == GoalConnection.RELATED_WEIGHT;

    /// <summary>The row of <paramref name="connection" />, whose sub-goal <paramref name="readout" /> sums up.</summary>
    public static ConnectedGoalRow From(GoalConnection connection, ConnectedGoalReadout readout) => new(readout.Goal, connection.Weight, readout.Standing, readout.Counting);
}

/// <summary>What the row of a sub-goal adds to its connection: the goal in short, how far it is and whether it counts.</summary>
public readonly record struct ConnectedGoalReadout(GoalSummary Goal, GoalStanding? Standing, GoalItemCounting Counting);
