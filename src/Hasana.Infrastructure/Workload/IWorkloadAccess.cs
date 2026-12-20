using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Workload;

/// <summary>Who may open a team's or a portfolio's Workload, the projects in its view, and who its rows are.</summary>
internal interface IWorkloadAccess
{
    /// <summary>
    ///     The Workload of <paramref name="scope" />: a team's for its members, those of a team above and workspace admins, viewing the readable projects of
    ///     the team and those below; a portfolio's for its readers, viewing the readable projects in it and in portfolios nested at any depth. Refuses with
    ///     <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.WorkloadNotAllowed" /> or <see cref="Refusal.UnknownPortfolio" />.
    /// </summary>
    Task<WorkloadOpening> RequireOpenAsync(WorkloadScope scope, CancellationToken cancellationToken);

    /// <summary>The open, dated tasks assigned to an active person in a team that a project in the view of <paramref name="opening" /> lists.</summary>
    IQueryable<TaskItem> HeldTasks(WorkloadOpening opening);

    /// <summary>
    ///     The ids of the teams <paramref name="opening" /> shows a group of: on a team's Workload, the team and every team below it; on a portfolio's,
    ///     the teams its <see cref="HeldTasks" /> are assigned in.
    /// </summary>
    Task<long[]> ReadGroupTeamIdsAsync(WorkloadOpening opening, CancellationToken cancellationToken);

    /// <summary>Whether the caller triages the Intake of each team in <paramref name="shown" />, or claims from it, by team id.</summary>
    Task<IReadOnlyDictionary<long, TriageRights>> ReadTriageAsync(TeamSubtree shown, CancellationToken cancellationToken);
}
