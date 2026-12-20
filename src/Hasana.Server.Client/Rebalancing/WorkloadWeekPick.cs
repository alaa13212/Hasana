using Hasana.Application.Workload;

namespace Hasana.Server.Client.Rebalancing;

/// <summary>A week of a member's row picked on a Workload, whose tasks the week pane shows.</summary>
public sealed record WorkloadWeekPick(WorkloadSeat Seat, DateOnly Week);
