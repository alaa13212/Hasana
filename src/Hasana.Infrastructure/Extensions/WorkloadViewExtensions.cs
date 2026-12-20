using Hasana.Application.Refusals;
using Hasana.Domain.Visibility;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class WorkloadViewExtensions
{
    /// <summary>
    ///     The team with <paramref name="teamId" /> and every team below it, for a person with <paramref name="personId" /> who may open its Workload;
    ///     refuses with <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.WorkloadNotAllowed" />.
    /// </summary>
    public static async Task<TeamSubtree> ReadWorkloadTeamsAsync(this HasanaDbContext db, long teamId, long personId, CancellationToken cancellationToken)
    {
        TeamSubtree shown = await db.ReadTeamSubtreeAsync(teamId, cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        if (!shown.Tree.RightsIn(teamId, standing).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.WorkloadNotAllowed);

        return shown;
    }

    /// <summary>The ids of the projects in the view of a Workload over the teams with <paramref name="teamIds" />: theirs that <paramref name="scope" /> reads.</summary>
    public static IQueryable<long> WorkloadViewProjectIds(this HasanaDbContext db, ReadScope scope, long[] teamIds) =>
        db.Projects.Where(scope.Projects).Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);
}
