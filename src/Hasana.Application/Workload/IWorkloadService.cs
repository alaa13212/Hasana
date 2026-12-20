using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Workload;

/// <summary>Workload: each member's dated, assigned, open tasks by week against their Weekly capacity.</summary>
[RemoteService]
public interface IWorkloadService
{
    /// <summary>
    ///     A team's Workload in task count over the asked weeks, for members of the team or a team above and workspace admins; refuses with
    ///     <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.WorkloadNotAllowed" /> or <see cref="Refusal.InvalidWorkloadRange" />.
    /// </summary>
    [Authorize]
    Task<TeamWorkload> GetTeamAsync(TeamWorkloadQuery query, CancellationToken cancellationToken);
}
