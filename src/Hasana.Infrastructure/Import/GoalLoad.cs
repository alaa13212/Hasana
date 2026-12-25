namespace Hasana.Infrastructure.Import;

/// <summary>Which crawled goal to bring into Hasana, and for which load.</summary>
internal readonly record struct GoalLoad(long LoadId, long AsanaGoalId);
