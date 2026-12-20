using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class TeamTreeTests
{
    private const long ART = 1;
    private const long CHARACTERS = 2;
    private const long RIGGING = 3;
    private const long ENVIRONMENTS = 4;
    private const long ENGINEERING = 5;

    /// <summary>Art, with Characters (and Rigging below it) and Environments below it; Engineering beside Art.</summary>
    private static readonly TeamTree TREE = new([
        new TeamNode(RIGGING, CHARACTERS),
        new TeamNode(ART, null),
        new TeamNode(CHARACTERS, ART),
        new TeamNode(ENVIRONMENTS, ART),
        new TeamNode(ENGINEERING, null),
    ]);

    [Fact]
    public void Ancestors_run_from_the_parent_to_the_top_of_the_tree() =>
        Assert.Equal([CHARACTERS, ART], TREE.AncestorsOf(RIGGING));

    [Fact]
    public void A_team_at_the_top_has_no_ancestors() =>
        Assert.Empty(TREE.AncestorsOf(ART));

    [Theory]
    [InlineData(RIGGING, ART, true)]
    [InlineData(ART, ART, true)]
    [InlineData(ART, RIGGING, false)]
    [InlineData(ENVIRONMENTS, CHARACTERS, false)]
    public void A_team_is_below_every_team_above_it_and_no_other(long team, long other, bool isBelow) =>
        Assert.Equal(isBelow, TREE.IsSameOrBelow(team, other));

    [Fact]
    public void A_parent_lead_acts_as_lead_and_Dispatcher_of_every_team_below()
    {
        WorkspaceStanding artDirector = Standing((ART, TeamRole.Lead));

        foreach (long team in new[] { ART, CHARACTERS, RIGGING, ENVIRONMENTS })
            Assert.True(TREE.RightsIn(team, artDirector).Has(TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers | TeamRight.CreateSubTeam | TeamRight.WorkOnProjects));

        Assert.Equal(TeamRights.NONE, TREE.RightsIn(ENGINEERING, artDirector));
    }

    [Fact]
    public void Lead_rights_never_flow_up_or_sideways()
    {
        WorkspaceStanding characterLead = Standing((CHARACTERS, TeamRole.Lead));

        Assert.Equal(TeamRights.NONE, TREE.RightsIn(ART, characterLead));
        Assert.Equal(TeamRights.NONE, TREE.RightsIn(ENVIRONMENTS, characterLead));
        Assert.True(TREE.RightsIn(RIGGING, characterLead).Has(TeamRight.Lead));
    }

    [Fact]
    public void A_parent_lead_holds_no_role_in_the_teams_below()
    {
        TeamRights rights = TREE.RightsIn(RIGGING, Standing((ART, TeamRole.Lead)));

        Assert.Null(rights.Role);
    }

    [Fact]
    public void A_Dispatcher_dispatches_in_their_team_and_every_team_below_but_manages_no_one()
    {
        WorkspaceStanding dispatcher = Standing((CHARACTERS, TeamRole.Dispatcher));

        Assert.Equal(new TeamRights(TeamRole.Dispatcher, TeamRight.Dispatch | TeamRight.WorkOnProjects | TeamRight.SeeWorkload), TREE.RightsIn(CHARACTERS, dispatcher));
        Assert.Equal(new TeamRights(null, TeamRight.Dispatch | TeamRight.WorkOnProjects | TeamRight.SeeWorkload), TREE.RightsIn(RIGGING, dispatcher));
        Assert.Equal(TeamRights.NONE, TREE.RightsIn(ART, dispatcher));
    }

    [Fact]
    public void A_sub_teams_member_is_not_a_member_of_its_parent()
    {
        WorkspaceStanding rigger = Standing((RIGGING, TeamRole.Member));

        Assert.Equal(new TeamRights(TeamRole.Member, TeamRight.WorkOnProjects | TeamRight.SeeWorkload), TREE.RightsIn(RIGGING, rigger));
        Assert.Equal(TeamRights.NONE, TREE.RightsIn(CHARACTERS, rigger));
    }

    [Fact]
    public void A_member_works_on_their_teams_projects_and_manages_nothing() =>
        Assert.Equal(new TeamRights(TeamRole.Member, TeamRight.WorkOnProjects | TeamRight.SeeWorkload), TREE.RightsIn(ART, Standing((ART, TeamRole.Member))));

    [Fact]
    public void A_guest_holds_their_role_and_no_rights() =>
        Assert.Equal(new TeamRights(TeamRole.Guest, TeamRight.None), TREE.RightsIn(ART, Standing((ART, TeamRole.Guest))));

    [Fact]
    public void A_lead_and_a_parent_lead_work_on_the_projects_of_every_team_they_lead()
    {
        WorkspaceStanding artDirector = Standing((ART, TeamRole.Lead));

        Assert.All(new[] { ART, RIGGING }, team => Assert.True(TREE.RightsIn(team, artDirector).Has(TeamRight.WorkOnProjects)));
        Assert.False(TREE.RightsIn(ENGINEERING, artDirector).Has(TeamRight.WorkOnProjects));
    }

    [Fact]
    public void A_parent_members_role_gives_no_work_on_the_projects_below()
    {
        TeamRights rights = TREE.RightsIn(RIGGING, Standing((ART, TeamRole.Member)));

        Assert.False(rights.Has(TeamRight.WorkOnProjects));
    }

    [Fact]
    public void Every_team_a_person_belongs_to_counts_equally()
    {
        WorkspaceStanding person = Standing((ENVIRONMENTS, TeamRole.Lead), (ENGINEERING, TeamRole.Guest), (RIGGING, TeamRole.Member));

        Assert.Equal(TeamRole.Lead, TREE.RightsIn(ENVIRONMENTS, person).Role);
        Assert.Equal(TeamRole.Guest, TREE.RightsIn(ENGINEERING, person).Role);
        Assert.Equal(TeamRole.Member, TREE.RightsIn(RIGGING, person).Role);
    }

    [Fact]
    public void A_workspace_admin_manages_and_moves_every_team_without_leading_it()
    {
        WorkspaceStanding admin = new(true, new Dictionary<long, TeamRole>());

        TeamRights rights = TREE.RightsIn(RIGGING, admin);

        Assert.Equal(TeamRight.ManageMembers | TeamRight.CreateSubTeam | TeamRight.Move | TeamRight.SeeWorkload, rights.Rights);
    }

    [Fact]
    public void A_workspace_admin_works_on_projects_only_through_a_role_they_hold()
    {
        WorkspaceStanding admin = new(true, new Dictionary<long, TeamRole> { [ART] = TeamRole.Member });

        Assert.True(TREE.RightsIn(ART, admin).Has(TeamRight.WorkOnProjects));
        Assert.False(TREE.RightsIn(ENGINEERING, admin).Has(TeamRight.WorkOnProjects));
    }

    [Fact]
    public void Nobody_has_rights_in_a_team_that_does_not_exist() =>
        Assert.Equal(TeamRights.NONE, TREE.RightsIn(99, new WorkspaceStanding(true, new Dictionary<long, TeamRole> { [99] = TeamRole.Lead })));

    private static WorkspaceStanding Standing(params (long Team, TeamRole Role)[] roles) =>
        new(false, roles.ToDictionary(role => role.Team, role => role.Role));
}
