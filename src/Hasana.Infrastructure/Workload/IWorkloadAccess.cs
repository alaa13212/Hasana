using Hasana.Application.Refusals;
using Hasana.Application.Workload;

namespace Hasana.Infrastructure.Workload;

/// <summary>Who may open a team's or a portfolio's Workload.</summary>
internal interface IWorkloadAccess
{
    /// <summary>
    ///     The Workload of <paramref name="scope" />: a team's for its members, those of a team above and workspace admins; a portfolio's for its readers.
    ///     Refuses with <see cref="Refusal.UnknownWorkloadScope" />, <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.WorkloadNotAllowed" /> or <see cref="Refusal.UnknownPortfolio" />.
    /// </summary>
    Task<WorkloadOpeningBase> RequireOpenAsync(WorkloadScope scope, CancellationToken cancellationToken);
}
