using Hasana.Domain.People;

namespace Hasana.Domain.Teams;

/// <summary>A person's standing in the workspace: whether they are a workspace admin, and their role in each team they belong to.</summary>
/// <param name="Roles">The person's role in each team they belong to, by team id.</param>
public sealed record WorkspaceStanding(bool IsWorkspaceAdmin, IReadOnlyDictionary<long, TeamRole> Roles)
{
    /// <summary>The standing of <paramref name="person" />, who holds <paramref name="memberships" /> and no others.</summary>
    public static WorkspaceStanding Of(Person person, IEnumerable<TeamMembership> memberships) =>
        new(person is { IsWorkspaceAdmin: true, IsDeactivated: false }, memberships.ToDictionary(membership => membership.TeamId, membership => membership.Role));
}
