namespace Hasana.Server.Client.Rebalancing;

/// <summary>A task picked on the Intake row of a team's group on a Workload, which the Intake pane shows.</summary>
public sealed record WorkloadIntakePick(long TeamId, long TaskId);
