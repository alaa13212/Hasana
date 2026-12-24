namespace Hasana.Infrastructure.ActivityGrids;

/// <summary>The work an Activity grid is on, private work included: the ids of its tasks and of its projects.</summary>
internal readonly record struct HeldWork(IQueryable<long> TaskIds, IQueryable<long> ProjectIds);
