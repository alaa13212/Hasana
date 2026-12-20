namespace Hasana.Application.Workload;

/// <summary>
///     A team's Workload: the first day of each week shown and of the current week, the organisation's work week, and the team and every team below
///     it in tree order.
/// </summary>
public sealed record TeamWorkload(long TeamId, string TeamName, IReadOnlyList<DateOnly> WeekStarts, DateOnly CurrentWeek, IReadOnlyList<DayOfWeek> WorkWeek, IReadOnlyList<WorkloadGroup> Groups);
