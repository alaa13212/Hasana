using Hasana.Application.Tasks;

namespace Hasana.Application.Workload;

/// <summary>
///     One team's part of a Workload. On a team's Workload: its members who are not guests, the dated tasks waiting in its own Intake that the
///     reader may read and that span the weeks shown, earliest first, and whether the reader triages that Intake or claims from it. On a portfolio's
///     Workload: whoever holds an open, dated task assigned in the team in a project of the portfolio, with no Intake tasks and no triage.
/// </summary>
public sealed record WorkloadGroup(long TeamId, string TeamName, IReadOnlyList<WorkloadMember> Members, IReadOnlyList<WorkloadTask> Intake, TriageRights Triage);
