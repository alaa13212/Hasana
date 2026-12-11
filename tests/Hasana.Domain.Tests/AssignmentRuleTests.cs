using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class AssignmentRuleTests
{
    private const long ART = 1;
    private const long CHARACTERS = 2;

    private static readonly TeamTree TREE = new([new TeamNode(ART, null), new TeamNode(CHARACTERS, ART)]);

    [Theory]
    [InlineData(TeamRole.Member, TeamRole.Member)]
    [InlineData(TeamRole.Member, TeamRole.Lead)]
    [InlineData(TeamRole.Member, TeamRole.Dispatcher)]
    public void A_member_assigns_another_member_of_the_team_directly(TeamRole assigner, TeamRole assignee) =>
        Assert.Null(AssignmentRule.Check(new AssignmentAttempt(InArt(assigner), IsLeadOnly: false, assignee)));

    [Theory]
    [InlineData(TeamRole.Lead)]
    [InlineData(TeamRole.Dispatcher)]
    public void In_a_lead_only_team_the_lead_and_Dispatchers_still_assign(TeamRole assigner) =>
        Assert.Null(AssignmentRule.Check(new AssignmentAttempt(InArt(assigner), IsLeadOnly: true, TeamRole.Member)));

    [Fact]
    public void In_a_lead_only_team_a_member_does_not_assign() =>
        Assert.Equal(AssignmentDenial.AssignerNotAllowed, AssignmentRule.Check(new AssignmentAttempt(InArt(TeamRole.Member), IsLeadOnly: true, TeamRole.Member)));

    [Fact]
    public void A_parent_Dispatcher_assigns_in_a_lead_only_team_below()
    {
        TeamRights rights = TREE.RightsIn(CHARACTERS, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [ART] = TeamRole.Dispatcher }));

        Assert.Null(AssignmentRule.Check(new AssignmentAttempt(rights, IsLeadOnly: true, TeamRole.Member)));
    }

    [Theory]
    [InlineData(TeamRole.Lead)]
    [InlineData(TeamRole.Dispatcher)]
    public void A_Guest_of_a_team_who_leads_or_dispatches_a_team_above_assigns_in_it(TeamRole roleAbove)
    {
        TeamRights rights = TREE.RightsIn(CHARACTERS, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [ART] = roleAbove, [CHARACTERS] = TeamRole.Guest }));

        Assert.Null(AssignmentRule.Check(new AssignmentAttempt(rights, IsLeadOnly: true, TeamRole.Member)));
    }

    [Fact]
    public void A_Guest_of_a_team_who_is_a_member_above_does_not_assign_in_it()
    {
        TeamRights rights = TREE.RightsIn(CHARACTERS, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [ART] = TeamRole.Member, [CHARACTERS] = TeamRole.Guest }));

        Assert.Equal(AssignmentDenial.AssignerNotAllowed, AssignmentRule.Check(new AssignmentAttempt(rights, IsLeadOnly: false, TeamRole.Member)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Guest_never_assigns(bool isLeadOnly) =>
        Assert.Equal(AssignmentDenial.AssignerNotAllowed, AssignmentRule.Check(new AssignmentAttempt(InArt(TeamRole.Guest), isLeadOnly, TeamRole.Member)));

    [Fact]
    public void A_Guest_is_never_assigned() =>
        Assert.Equal(AssignmentDenial.AssigneeIsGuest, AssignmentRule.Check(new AssignmentAttempt(InArt(TeamRole.Lead), IsLeadOnly: false, TeamRole.Guest)));

    [Fact]
    public void Someone_outside_the_team_is_not_assigned() =>
        Assert.Equal(AssignmentDenial.AssigneeNotInTeam, AssignmentRule.Check(new AssignmentAttempt(InArt(TeamRole.Lead), IsLeadOnly: false, null)));

    [Fact]
    public void Someone_outside_the_team_does_not_assign_in_it() =>
        Assert.Equal(AssignmentDenial.AssignerNotAllowed, AssignmentRule.Check(new AssignmentAttempt(TeamRights.NONE, IsLeadOnly: false, TeamRole.Member)));

    private static TeamRights InArt(TeamRole role) =>
        TREE.RightsIn(ART, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [ART] = role }));
}
