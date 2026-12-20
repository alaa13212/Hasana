namespace Hasana.Application.Workload;

/// <summary>One team's part of a Workload: its members who are not guests.</summary>
public sealed record WorkloadGroup(long TeamId, string TeamName, IReadOnlyList<WorkloadMember> Members);
