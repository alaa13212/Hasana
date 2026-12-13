using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TeamsPageTests : LocalisedContextBase
{
    private readonly StubBrowserElements _elements = new();

    public TeamsPageTests() => Services.AddSingleton<IBrowserElements>(_elements);

    [Theory]
    [InlineData("en", "Teams", "Team name", "Create team")]
    [InlineData("ar", "الفرق", "اسم الفريق", "إنشاء فريق")]
    public void Teams_speaks_its_language(string code, string title, string teamName, string create)
    {
        UseLanguage(code);

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(teamName, page.Find("label[for=team-name]").TextContent);
        Assert.Equal(create, page.Find("button[type=submit]").TextContent);
    }

    [Fact]
    public void The_tree_nests_each_team_under_its_parent_with_names_as_typed()
    {
        UseLanguage("en");

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(["Art", "Engineering"], page.FindAll("ul.team-tree > li > a .team-name > bdi").Select(name => name.TextContent));
        Assert.Equal("الشخصيات", page.Find("ul.team-tree > li > ul > li > a .team-name > bdi[dir=auto]").TextContent);
        Assert.Equal("Rigging", page.Find("ul.team-tree > li > ul > li > ul > li > a .team-name > bdi").TextContent);
        Assert.Equal("/teams/3", page.Find("ul.team-tree > li > ul > li > ul > li > a").GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "Led by هدى الحربي", "Members: 4")]
    [InlineData("ar", "يقوده هدى الحربي", "الأعضاء: 4")]
    public void Each_team_says_who_leads_it_and_how_many_belong_to_it(string code, string leads, string members)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TEAM_LIST with { Teams = [DefaultServerAnswers.TEAM_LIST.Teams[0] with { MemberCount = 4, Leads = [DefaultServerAnswers.HUDA] }] });

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal([leads, members], page.FindAll(".team-name .text-muted > span:not([aria-hidden])").Select(text => text.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Lead")]
    [InlineData("ar", "قائد")]
    public void Each_team_shows_the_role_the_person_holds_in_it(string code, string lead)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            new TeamList(false, DefaultServerAnswers.TEAM_LIST.Teams
                .Select(team => team with { Rights = team.Id == DefaultServerAnswers.CHARACTERS ? new TeamRights(TeamRole.Lead, TeamRight.Lead) : TeamRights.NONE })
                .ToList()));

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(lead, page.Find(".badge").TextContent);
    }

    [Fact]
    public void Only_a_workspace_admin_is_offered_a_new_team_at_the_top()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            new TeamList(false, DefaultServerAnswers.TEAM_LIST.Teams.Select(team => team with { Rights = TeamRights.NONE }).ToList()));

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Empty(page.FindAll("#create-team, #create-team-open"));
    }

    [Fact]
    public void Creating_a_team_sends_it_to_the_top_closes_the_dialog_and_clears_the_name()
    {
        UseLanguage("en");
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        page.Find("#team-name").Change("Animation");
        page.Find("#create-team-form").Submit();

        NewTeamForm sent = Assert.Single(Server.Sent<ITeamService, NewTeamForm>(service => service.CreateTeamAsync(default!, default)));
        Assert.Equal(("Animation", (long?)null), (sent.Name, sent.ParentId));
        Assert.Equal(["create-team"], _elements.ClosedDialogs);
        Assert.Equal(string.Empty, page.Find("#team-name").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Enter the team's name.")]
    [InlineData("ar", "أدخل اسم الفريق.")]
    public void A_blank_name_is_refused_before_anything_is_sent(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        page.Find("#create-team-form").Submit();

        Assert.Empty(Server.CallsTo<ITeamService>(service => service.CreateTeamAsync(default!, default)));
        Assert.Equal(refusal, page.Find("#team-name-refusal").TextContent);
    }

    [Fact]
    public void A_refusal_from_the_server_shows_on_the_form()
    {
        UseLanguage("en");
        Server.Refuse<ITeamService>(service => service.CreateTeamAsync(default!, default), Refusal.TeamCreationNotAllowed);
        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        page.Find("#team-name").Change("Animation");
        page.Find("#create-team-form").Submit();

        Assert.Contains("Only a workspace admin", page.Find("form [role=alert]").TextContent);
        Assert.Empty(_elements.ClosedDialogs);
    }

    [Theory]
    [InlineData("en", "No teams yet.")]
    [InlineData("ar", "لا توجد فرق بعد.")]
    public void An_empty_workspace_says_it_has_no_teams(string code, string message)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), new TeamList(false, []));

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(message, page.Find("p").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Teams_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Render<TeamsPage>());
    }
}
