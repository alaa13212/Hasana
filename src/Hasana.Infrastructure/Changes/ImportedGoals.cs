namespace Hasana.Infrastructure.Changes;

/// <summary>Goals that the load with the id <paramref name="LoadId" /> added, by their ids.</summary>
internal readonly record struct ImportedGoals(long LoadId, long[] GoalIds);
