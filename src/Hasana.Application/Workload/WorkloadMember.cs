using Hasana.Application.People;

namespace Hasana.Application.Workload;

/// <summary>
///     A member's row of a Workload: their Weekly capacity in the Workload's measure, null for a field name with none, each week shown and the
///     tasks spanning them, earliest first.
/// </summary>
public sealed record WorkloadMember(PersonSummary Person, decimal? Capacity, IReadOnlyList<WorkloadWeek> Weeks, IReadOnlyList<WorkloadTask> Tasks);
