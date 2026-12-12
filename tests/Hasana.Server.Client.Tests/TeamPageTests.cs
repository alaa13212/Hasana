using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TeamPageTests : LocalisedContextBase
{
    private readonly StubTeamService _teams = new();

    public TeamPageTests()
    {
        Services.AddSingleton<ITeamService>(_teams);
        Services.AddSingleton<IProjectService>(new StubProjectService());
    }

    [Theory]
    [InlineData("en", "Teams", "Members", "Sub-teams", "Projects", "Lead")]
    [InlineData("ar", "الفرق", "الأعضاء", "الفرق الفرعية", "المشاريع", "قائد")]
    public void A_team_page_speaks_its_language(string code, string teams, string members, string subTeams, string projects, string lead)
    {
        UseLanguage(code);
        _teams.GiveRights(_ => TeamRights.NONE);

        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        Assert.Equal(teams, page.Find(".breadcrumbs a").TextContent);
        Assert.Equal([members, subTeams, projects], page.FindAll("h2").Select(heading => heading.TextContent));
        Assert.Equal(lead, page.Find("#members .badge").TextContent);
    }

    [Theory]
    [InlineData("en", "Intake")]
    [InlineData("ar", "طلبات الفريق")]
    public void A_team_page_leads_to_the_teams_Intake(string code, string intake)
    {
        UseLanguage(code);

        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        Assert.Equal(intake, page.Find("#team-intake").TextContent.Trim());
        Assert.Equal($"/teams/{StubTeamService.CHARACTERS}/intake", page.Find("#team-intake").GetAttribute("href"));
    }

    [Fact]
    public void A_team_page_shows_the_teams_above_it_and_its_name_as_typed()
    {
        UseLanguage("en");

        IRenderedComponent<TeamPage> page = Show(StubTeamService.RIGGING);

        Assert.Equal(["Teams", "Art", "الشخصيات"], page.FindAll(".breadcrumbs a").Select(link => link.TextContent));
        Assert.Equal("/teams/2", page.FindAll(".breadcrumbs a")[2].GetAttribute("href"));
        Assert.Equal("Rigging", page.Find("h1 bdi[dir=auto]").TextContent);
    }

    [Fact]
    public void A_member_sees_who_belongs_and_changes_nothing()
    {
        UseLanguage("en");
        _teams.GiveRights(team => team == StubTeamService.CHARACTERS ? new TeamRights(TeamRole.Member, TeamRight.None) : TeamRights.NONE);

        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        Assert.Equal("Your role: Member", page.Find("#your-standing").TextContent);
        Assert.Equal(["Saad Al-Qahtani", "منى السعود"], page.FindAll("#members bdi").Select(name => name.TextContent));
        Assert.Empty(page.FindAll("form"));
        Assert.Empty(page.FindAll("#members select"));
        Assert.Equal(0, _teams.PeopleReads);
    }

    [Theory]
    [InlineData("en", "You lead a team above this one, so you act as its lead and Dispatcher.")]
    [InlineData("ar", "أنت قائد فريق أعلى من هذا الفريق، لذا تعمل قائدًا وموزّعًا له.")]
    public void A_parent_lead_is_told_they_act_as_lead_and_manages_the_team(string code, string standing)
    {
        UseLanguage(code);
        _teams.GiveRights(_ => new TeamRights(null, TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers | TeamRight.CreateSubTeam));

        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        Assert.Equal(standing, page.Find("#your-standing").TextContent);
        Assert.Equal(2, page.FindAll("#members select").Count);
        Assert.NotNull(page.Find("#new-member"));
        Assert.NotNull(page.Find("#sub-team-name"));
        Assert.Empty(page.FindAll("#place-under"));
    }

    [Fact]
    public void While_memberships_follow_the_provider_a_manager_sees_them_read_only()
    {
        UseLanguage("en");
        _teams.List = _teams.List with { Source = TeamSource.ProviderGroups };

        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        Assert.Equal(["Saad Al-Qahtani", "منى السعود"], page.FindAll("#members bdi").Select(name => name.TextContent));
        Assert.Empty(page.FindAll("#members select"));
        Assert.Empty(page.FindAll("#new-member"));
        Assert.Equal("Memberships follow the provider's groups, so they change at each member's next sign-in.", page.Find("#memberships-follow-provider").TextContent);
        Assert.NotNull(page.Find("#sub-team-name"));
    }

    [Fact]
    public void Adding_a_person_offers_only_people_outside_the_team_and_sends_their_role()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        IElement people = page.Find("#new-member");
        Assert.Equal(["Choose a person", "هدى الحربي (huda@alnoor.example)"], people.QuerySelectorAll("option").Select(option => option.TextContent));
        people.Change("1");
        page.Find("#new-member-role").Change("3");
        page.Find("#new-member").Closest("form")!.Submit();

        Assert.Equal((StubTeamService.CHARACTERS, StubTeamService.HUDA.Id, TeamRole.Guest), Assert.Single(_teams.MemberChanges));
    }

    [Fact]
    public void Adding_without_choosing_a_person_is_refused_before_anything_is_sent()
    {
        UseLanguage("ar");
        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        page.Find("#new-member").Closest("form")!.Submit();

        Assert.Empty(_teams.MemberChanges);
        Assert.Equal("اختر شخصًا من القائمة.", page.Find("#new-member-refusal").TextContent);
    }

    [Fact]
    public void A_manager_changes_a_role_and_removes_a_member_from_the_list()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        page.Find($"#role-{StubTeamService.MONA.Id}").Change("1");
        page.Find($"#remove-{StubTeamService.SAAD.Id}").Click();

        Assert.Equal((StubTeamService.CHARACTERS, StubTeamService.MONA.Id, TeamRole.Dispatcher), Assert.Single(_teams.MemberChanges));
        Assert.Equal((StubTeamService.CHARACTERS, StubTeamService.SAAD.Id), Assert.Single(_teams.Removals));
        Assert.Equal("Remove Saad Al-Qahtani", page.Find($"#remove-{StubTeamService.SAAD.Id}").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("en", "Only a workspace admin, or a lead of this team or a team above it, can change who belongs to it.")]
    [InlineData("ar", "لا يغيّر أعضاء هذا الفريق إلا مسؤول مساحة العمل أو قائد هذا الفريق أو فريق أعلى منه.")]
    public void A_refused_change_to_the_list_says_why(string code, string message)
    {
        UseLanguage(code);
        _teams.Refusal = Refusal.MembershipChangeNotAllowed;
        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        page.Find($"#remove-{StubTeamService.MONA.Id}").Click();

        Assert.Equal(message, page.Find("[role=alert].alert").TextContent);
    }

    [Fact]
    public void Creating_a_sub_team_sends_it_under_this_team()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        Assert.Equal(["Rigging"], page.FindAll("#sub-teams a .team-name > bdi").Select(name => name.TextContent));
        page.Find("#sub-team-name").Change("Faces");
        page.Find("#sub-team-name").Closest("form")!.Submit();

        NewTeamForm sent = Assert.Single(_teams.Created);
        Assert.Equal(("Faces", (long?)StubTeamService.CHARACTERS), (sent.Name, sent.ParentId));
    }

    [Fact]
    public void A_workspace_admin_moves_a_team_anywhere_but_under_itself()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        IElement parents = page.Find("#place-under");
        Assert.Equal(["Top of the tree", "Art", "Engineering"], parents.QuerySelectorAll("option").Select(option => option.TextContent));
        Assert.Equal("1", parents.GetAttribute("value"));
        parents.Change("2");
        parents.Closest("form")!.Submit();

        Assert.Equal((StubTeamService.CHARACTERS, (long?)StubTeamService.ENGINEERING), Assert.Single(_teams.Moves));
    }

    [Fact]
    public void A_team_page_links_to_the_projects_the_team_owns()
    {
        UseLanguage("en");

        IRenderedComponent<TeamPage> page = Show(StubTeamService.CHARACTERS);

        Assert.Equal("/projects/1", Assert.Single(page.FindAll("#team-projects a")).GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "This team does not exist.")]
    [InlineData("ar", "هذا الفريق غير موجود.")]
    public void A_team_that_does_not_exist_says_so(string code, string message)
    {
        UseLanguage(code);

        IRenderedComponent<TeamPage> page = Show(99);

        Assert.Equal(message, page.Find("h1").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_team_page_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Show(StubTeamService.CHARACTERS));
    }

    private IRenderedComponent<TeamPage> Show(long teamId) =>
        Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, teamId));
}
