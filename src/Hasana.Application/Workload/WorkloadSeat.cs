namespace Hasana.Application.Workload;

/// <summary>A member's row of a Workload: the person, and the team they are a member of there.</summary>
public sealed record WorkloadSeat(long TeamId, long PersonId);
