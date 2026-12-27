namespace Hasana.Application.Tasks;

/// <summary>What was read of the caller's rights to a task that a list shows.</summary>
/// <param name="OwnTeamId">The other team in which they would take the task on; null for the task's own team.</param>
public sealed record TaskRowReadout(bool CanAssign, TaskDateRights? Dates, TaskActs Acts, long? OwnTeamId);
