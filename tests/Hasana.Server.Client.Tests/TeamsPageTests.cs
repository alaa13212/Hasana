using Bunit;
using Hasana.Application.HomePages;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class TeamsPageTests : LocalisedContextBase
{
    [Theory]
    [InlineData("en", "Teams", "Find a team or person", "Add a team…")]
    [InlineData("ar", "الفرق", "ابحث عن فريق أو شخص", "أضف فريقًا…")]
    public void Teams_speaks_its_language(string code, string title, string find, string add)
    {
        UseLanguage(code);

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(find, page.Find("#find-team").GetAttribute("placeholder"));
        Assert.Equal(add, page.Find("#add-team").GetAttribute("placeholder"));
    }

    [Fact]
    public void The_tree_nests_each_team_under_its_parent_with_names_as_typed()
    {
        UseLanguage("en");

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(["Art", "Engineering"], page.FindAll("ul.team-tree > li > .item-row a bdi").Select(name => name.TextContent));
        Assert.Equal("الشخصيات", page.Find("ul.team-tree > li > ul > li > .item-row a bdi[dir=auto]").TextContent);
        Assert.Equal("Rigging", page.Find("ul.team-tree > li > ul > li > ul > li > .item-row a bdi").TextContent);
        Assert.Equal("/teams/3", page.Find("ul.team-tree > li > ul > li > ul > li > .item-row a").GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "Members: 4")]
    [InlineData("ar", "الأعضاء: 4")]
    public void Each_team_leads_to_who_leads_it_and_says_how_many_belong_to_it(string code, string members)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TEAM_LIST with { Teams = [DefaultServerAnswers.TEAM_LIST.Teams[0] with { MemberCount = 4, Leads = [DefaultServerAnswers.HUDA] }] });

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal((DefaultServerAnswers.HUDA.Name, PersonLink.PathOf(DefaultServerAnswers.HUDA.Id)), (page.Find(".team-lead a bdi").TextContent, page.Find(".team-lead a").GetAttribute("href")));
        Assert.Equal(members, page.Find(".team-size > span:not([aria-hidden])").TextContent.Replace('\u00a0', ' ').Trim());
    }

    [Theory]
    [InlineData("en", "Lead")]
    [InlineData("ar", "قائد")]
    public void Each_team_shows_the_role_the_person_holds_in_it(string code, string lead)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.CHARACTERS ? new TeamRights(TeamRole.Lead, TeamRight.Lead) : TeamRights.NONE));

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(lead, Assert.Single(page.FindAll(".team-role"), cell => cell.TextContent.Trim().Length > 0).TextContent.Trim().Split('\u00a0')[^1].Trim());
    }

    [Fact]
    public void Only_a_workspace_admin_is_offered_a_new_team_at_the_top()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Empty(page.FindAll("#add-team"));
    }

    [Fact]
    public async Task A_team_is_added_at_the_top_by_its_name_alone_and_goes_back_into_the_box_when_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> made = Server.Hold<ITeamService>(service => service.CreateTeamAsync(default!, default));
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        page.Find("#add-team").Input(" Animation ");
        page.Find("#add-team").KeyDown("Enter");

        NewTeamForm sent = Assert.Single(Server.Sent<ITeamService, NewTeamForm>(service => service.CreateTeamAsync(default!, default)));
        Assert.Equal(("Animation", (long?)null), (sent.Name, sent.ParentId));
        Assert.Contains("Animation", page.Find("#teams").TextContent, StringComparison.Ordinal);
        Assert.Equal(string.Empty, page.Find("#add-team").GetAttribute("value") ?? string.Empty);

        await page.InvokeAsync(() => made.SetException(new RefusedException(Refusal.TeamCreationNotAllowed)));

        page.WaitForAssertion(() => Assert.Contains("Only a workspace admin", page.Find("[role=alert]").TextContent));
        Assert.DoesNotContain("Animation", page.Find("#teams").TextContent, StringComparison.Ordinal);
        Assert.Equal("Animation", page.Find("#add-team").GetAttribute("value"));
    }

    [Fact]
    public void A_blank_name_adds_nothing()
    {
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        page.Find("#add-team").Input("  ");
        page.Find("#add-team").KeyDown("Enter");

        Assert.Empty(Server.CallsTo<ITeamService>(service => service.CreateTeamAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "No team matches.")]
    [InlineData("ar", "لا يوجد فريق مطابق.")]
    public void A_team_is_found_by_its_name_or_its_lead_and_stands_under_the_teams_above_it(string code, string none)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TEAM_LIST with
        {
            Teams = [.. DefaultServerAnswers.TEAM_LIST.Teams.Select(team => team.Id == DefaultServerAnswers.ENGINEERING ? team with { Leads = [DefaultServerAnswers.HUDA] } : team)],
        });
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        page.Find("#find-team").Input("rigg");
        Assert.Equal(["Art", "الشخصيات", "Rigging"], Names());
        page.Find("#find-team").Input("هدى");
        Assert.Equal(["Engineering"], Names());
        page.Find("#find-team").Input("poster");
        Assert.Equal(none, page.Find(".empty-line").TextContent.Trim());

        IEnumerable<string> Names() => page.FindAll("#teams .team-name bdi").Select(name => name.TextContent);
    }

    [Theory]
    [InlineData("en", "12 open", "3 late")]
    [InlineData("ar", "12 مفتوحة", "3 متأخرة")]
    public void Each_team_shows_its_faces_and_its_work_and_is_found_by_someone_in_it(string code, string open, string late)
    {
        UseLanguage(code);
        AnswerEngineering();

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(2, Assert.Single(page.FindAll(".team-faces")).QuerySelectorAll(".avatar-initials").Length);
        Assert.Equal([open, late], page.FindAll(".team-work .work-figures > span").Select(figure => figure.TextContent));
        page.Find("#find-team").Input("omar");
        Assert.Equal(["Engineering"], page.FindAll("#teams .team-name bdi").Select(name => name.TextContent));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_teams_show_before_their_members_and_work_arrive_and_stay_when_those_are_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<IReadOnlyList<TeamRoster>> rosters = Server.Hold<ITeamService, IReadOnlyList<TeamRoster>>(service => service.GetRostersAsync(default));
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();
        Assert.Equal(4, page.FindAll("#teams .team-name").Count);

        rosters.SetException(new RefusedException(Refusal.NoConnection));

        Assert.Equal(4, page.FindAll("#teams .team-name").Count);
        Assert.Empty(page.FindAll("[role=alert], .team-faces"));
    }

    [Fact]
    public void My_teams_shows_only_the_teams_the_person_is_in_and_those_above()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.CHARACTERS ? new TeamRights(TeamRole.Member, TeamRight.None) : TeamRights.NONE));
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        page.Find("#quick-my-teams").Click();
        Assert.Equal(["Art", "الشخصيات"], page.FindAll("#teams .team-name bdi").Select(name => name.TextContent));
        page.Find("#quick-my-teams").Click();
        Assert.Equal(4, page.FindAll("#teams .team-name").Count);
    }

    [Theory]
    [InlineData("en", "No teams yet.")]
    [InlineData("ar", "لا توجد فرق بعد.")]
    public void An_empty_workspace_says_it_has_no_teams(string code, string message)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), new TeamList(false, [], TeamSource.Hasana));

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(message, page.Find("p").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Teams_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Render<TeamsPage>());
    }

    /// <summary>Has two people in Engineering, which has work.</summary>
    private void AnswerEngineering()
    {
        Server.Answer<ITeamService, IReadOnlyList<TeamRoster>>(service => service.GetRostersAsync(default),
            [TeamRoster.From(DefaultServerAnswers.ENGINEERING, [TeamMember.From(DefaultServerAnswers.HUDA, TeamRole.Lead), TeamMember.From(DefaultServerAnswers.OMAR, TeamRole.Member)])]);
        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default),
            [new TeamNumbers(DefaultServerAnswers.ENGINEERING, "Engineering", 12, 3, 4, 1, 2, 1)]);
    }
}
