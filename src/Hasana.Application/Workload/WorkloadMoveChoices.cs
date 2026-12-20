using Hasana.Application.Refusals;

namespace Hasana.Application.Workload;

/// <summary>
///     What the caller may do with a task on a Workload: why its dates may not move, null when they may, and where reassigning it to each member's
///     row takes it.
/// </summary>
public sealed record WorkloadMoveChoices(Refusal? DatesRefusal, IReadOnlyList<WorkloadReassignChoice> Seats);
