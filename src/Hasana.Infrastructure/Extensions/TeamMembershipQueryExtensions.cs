using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamMembershipQueryExtensions
{
    /// <summary>Memberships in teams that take work.</summary>
    public static IQueryable<TeamMembership> OfTeamsInUse(this IQueryable<TeamMembership> memberships) => memberships.Where(membership => membership.Team.RetiredAt == null);

    /// <summary>Memberships of people who are not deactivated, which are those that make up a team.</summary>
    public static IQueryable<TeamMembership> OfActivePeople(this IQueryable<TeamMembership> memberships) => memberships.Where(membership => membership.Person.DeactivatedAt == null);

    /// <summary>The memberships in which tasks can be assigned: those of active people in teams that take work, but as Guests.</summary>
    public static IQueryable<TeamMembership> Assignable(this IQueryable<TeamMembership> memberships) =>
        memberships.OfTeamsInUse().OfActivePeople().Where(membership => membership.Role != TeamRole.Guest);

    /// <summary>Memberships in teams that take work, in the order a person's teams are tried for a task of <paramref name="taskTeamId" />: that team, then the others by name.</summary>
    public static IOrderedQueryable<TeamMembership> InPlacingOrder(this IQueryable<TeamMembership> memberships, long taskTeamId) =>
        memberships.OfTeamsInUse().OrderByDescending(membership => membership.TeamId == taskTeamId).ThenBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId);
}
