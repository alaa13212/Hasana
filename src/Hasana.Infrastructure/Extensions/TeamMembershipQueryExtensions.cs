using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamMembershipQueryExtensions
{
    /// <summary>Memberships in teams that take work, in the order a person's teams are tried for a task of <paramref name="taskTeamId" />: that team, then the others by name.</summary>
    public static IOrderedQueryable<TeamMembership> InPlacingOrder(this IQueryable<TeamMembership> memberships, long taskTeamId) =>
        memberships.Where(membership => membership.Team.RetiredAt == null).OrderByDescending(membership => membership.TeamId == taskTeamId).ThenBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId);
}
