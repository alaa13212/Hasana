using Hasana.Application.Workload;

namespace Hasana.Server.Client.Rebalancing;

/// <summary>A task bar being dragged on a Workload: the task, the row it was on, and the day of the range shown it was held by, counted from 0.</summary>
public sealed record WorkloadGrab(WorkloadTask Task, WorkloadSeat Seat, int Day);
