using Hasana.Application.Workload;

namespace Hasana.Server.Client.Rebalancing;

/// <summary>A move someone makes on a Workload, with the name of the task it moves.</summary>
public sealed record WorkloadMove(WorkloadMoveForm Form, string TaskName);
