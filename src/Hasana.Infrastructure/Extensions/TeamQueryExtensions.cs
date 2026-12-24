using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamQueryExtensions
{
    /// <summary>Refuses with <see cref="Refusal.UnknownTeam" /> unless a team has <paramref name="teamId" />.</summary>
    public static async Task RequireTeamAsync(this HasanaDbContext db, long? teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);
    }

    /// <summary>Whether a person's teams, as <paramref name="tree" /> places them, let them work on the projects of the team with <paramref name="teamId" />.</summary>
    public static Expression<Func<Person, bool>> WorksOnProjectsOf(this HasanaDbContext db, long teamId, TeamTree tree)
    {
        long[] teamIdsAbove = tree.AncestorsOf(teamId).ToArray();
        TeamRole[] ownRoles = RolesWorkingFrom(teamId);
        TeamRole[] rolesAbove = teamIdsAbove.Length > 0 ? RolesWorkingFrom(teamIdsAbove[0]) : [];
        return person => db.TeamMemberships.Any(membership => membership.PersonId == person.Id
                                                              && ((membership.TeamId == teamId && ownRoles.Contains(membership.Role))
                                                                  || (teamIdsAbove.Contains(membership.TeamId) && rolesAbove.Contains(membership.Role))));

        // The roles that, held in one team, let a person work on the projects of the owning team.
        TeamRole[] RolesWorkingFrom(long heldInId) => Enum.GetValues<TeamRole>()
            .Where(role => tree.RightsIn(teamId, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [heldInId] = role })).Has(TeamRight.WorkOnProjects))
            .ToArray();
    }
}
