using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>An open task, with what says who may change its dates.</summary>
/// <param name="TeamId">The team whose lead and Dispatchers may change them.</param>
/// <param name="TeamName">The name of that team; null when the task is in no team and another project owns it.</param>
public sealed record OpenTask(long Id, TaskDateStanding Standing, long TeamId, string? TeamName);
