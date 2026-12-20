namespace Hasana.Application.Workload;

/// <summary>
///     One team's part of a Workload. On a team's Workload: its members who are not guests, and its own <paramref name="Intake" />. On a portfolio's
///     Workload: every active person holding an open, dated task assigned in the team in a project of the portfolio, and no Intake.
/// </summary>
public sealed record WorkloadGroup(long TeamId, string TeamName, IReadOnlyList<WorkloadMember> Members, WorkloadIntake? Intake);
