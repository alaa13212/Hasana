using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Workload;

/// <summary>Who may open a team's Workload, and the projects in its view.</summary>
internal interface IWorkloadAccess
{
    /// <summary>
    ///     The team with <paramref name="teamId" /> and every team below it, when the caller may open its Workload; refuses with
    ///     <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.WorkloadNotAllowed" />.
    /// </summary>
    Task<TeamSubtree> RequireTeamsAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The ids of the projects in the view of a Workload over the teams with <paramref name="teamIds" />: theirs that <paramref name="scope" /> reads.</summary>
    IQueryable<long> ViewProjectIds(ReadScope scope, long[] teamIds);

    /// <summary>Whether the caller triages the Intake of each team in <paramref name="shown" />, or claims from it, by team id.</summary>
    Task<IReadOnlyDictionary<long, TriageRights>> ReadTriageAsync(TeamSubtree shown, CancellationToken cancellationToken);
}
