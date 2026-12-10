using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class GroupMappingTests
{
    private const long ART = 1;
    private const long ENGINEERING = 2;

    private static readonly GroupMapping[] MAPPINGS =
    [
        new() { Group = "art-leads", TeamId = ART, Role = TeamRole.Lead },
        new() { Group = "art-staff", TeamId = ART, Role = TeamRole.Member },
        new() { Group = "art-guests", TeamId = ART, Role = TeamRole.Guest },
        new() { Group = "engineers", TeamId = ENGINEERING, Role = TeamRole.Member },
        new() { Group = "directory-admins" },
    ];

    [Fact]
    public void A_group_gives_its_role_in_its_team()
    {
        WorkspaceStanding standing = GroupMapping.StandingFor(MAPPINGS, ["engineers"]);

        Assert.False(standing.IsWorkspaceAdmin);
        Assert.Equal(new Dictionary<long, TeamRole> { [ENGINEERING] = TeamRole.Member }, standing.Roles);
    }

    [Fact]
    public void Two_roles_in_one_team_resolve_to_the_strongest()
    {
        WorkspaceStanding standing = GroupMapping.StandingFor(MAPPINGS, ["art-guests", "art-leads", "art-staff"]);

        Assert.Equal(new Dictionary<long, TeamRole> { [ART] = TeamRole.Lead }, standing.Roles);
    }

    [Fact]
    public void A_role_in_each_of_two_teams_is_kept_per_team()
    {
        WorkspaceStanding standing = GroupMapping.StandingFor(MAPPINGS, ["art-guests", "engineers"]);

        Assert.Equal(new Dictionary<long, TeamRole> { [ART] = TeamRole.Guest, [ENGINEERING] = TeamRole.Member }, standing.Roles);
    }

    [Fact]
    public void A_group_mapped_to_workspace_admin_makes_the_person_an_admin()
    {
        Assert.True(GroupMapping.StandingFor(MAPPINGS, ["directory-admins"]).IsWorkspaceAdmin);
        Assert.False(GroupMapping.StandingFor(MAPPINGS, ["engineers"]).IsWorkspaceAdmin);
    }

    [Fact]
    public void Groups_nobody_mapped_give_nothing_and_names_match_exactly()
    {
        WorkspaceStanding standing = GroupMapping.StandingFor(MAPPINGS, ["unknown", "Engineers", "art-leads "]);

        Assert.False(standing.IsWorkspaceAdmin);
        Assert.Empty(standing.Roles);
    }
}
