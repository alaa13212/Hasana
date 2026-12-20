using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Workload;

/// <summary>Workload: each member's dated, assigned, open tasks by week against their Weekly capacity.</summary>
[RemoteService]
public interface IWorkloadService
{
    /// <summary>
    ///     A team's Workload over the asked weeks in task count or a number field name, for members of the team or a team above and workspace admins;
    ///     refuses with <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.WorkloadNotAllowed" />, <see cref="Refusal.InvalidWorkloadRange" /> or
    ///     <see cref="Refusal.UnknownWeeklyCapacityMeasure" />.
    /// </summary>
    [Authorize]
    Task<TeamWorkload> GetTeamAsync(TeamWorkloadQuery query, CancellationToken cancellationToken);
}
