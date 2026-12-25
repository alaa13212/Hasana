namespace Hasana.Application.Goals;

/// <summary>A goal folded open in a list of goals, with the goals listed under it.</summary>
public sealed record OpenedGoal(long GoalId, IReadOnlyList<GoalListRow> Subgoals)
{
    /// <summary>The goal with <paramref name="goalId" /> folded open on <paramref name="subgoals" />.</summary>
    public static OpenedGoal From(long goalId, IEnumerable<GoalListRow> subgoals) => new(goalId, subgoals.ToList());
}
