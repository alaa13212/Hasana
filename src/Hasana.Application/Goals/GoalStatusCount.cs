namespace Hasana.Application.Goals;

/// <summary>How many goals of a list are going one way.</summary>
public sealed record GoalStatusCount(GoalStatusFilter Status, int Count);
