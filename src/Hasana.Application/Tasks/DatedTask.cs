using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task with a Due date, as far as who may change its dates goes.</summary>
/// <param name="TeamId">The team whose lead and Dispatchers may change them.</param>
/// <param name="TeamName">The name of that team; null when the task is in no team and another project owns it.</param>
public sealed record DatedTask(long Id, TaskDateStanding Standing, long TeamId, string? TeamName);
