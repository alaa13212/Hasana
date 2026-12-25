namespace Hasana.Application.Goals;

/// <summary>A goal folded open in a list of goals, with the goals listed under it.</summary>
public sealed record OpenedGoal(long GoalId, IReadOnlyList<GoalListRow> Subgoals);
