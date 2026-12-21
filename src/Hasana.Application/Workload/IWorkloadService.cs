using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Workload;

/// <summary>Workload: each member's dated, assigned, open tasks by week against their Weekly capacity.</summary>
[RemoteService]
public interface IWorkloadService
{
    /// <summary>
    ///     A team's Workload, for members of the team or a team above and workspace admins, or a portfolio's, for its readers, in task count or a number
    ///     field name; refuses with <see cref="Refusal.UnknownWorkloadScope" />, <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.UnknownPortfolio" />,
    ///     <see cref="Refusal.WorkloadNotAllowed" />, <see cref="Refusal.InvalidWorkloadRange" /> or <see cref="Refusal.UnknownWeeklyCapacityMeasure" />.
    /// </summary>
    [Authorize]
    Task<WorkloadDetail> GetAsync(WorkloadQuery query, CancellationToken cancellationToken);
}
