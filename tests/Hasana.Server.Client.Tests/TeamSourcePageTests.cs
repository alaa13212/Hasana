using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.TeamSources;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TeamSourcePageTests : LocalisedContextBase
{
    private static readonly MappedGroup ADMINS = new(1, "directory-admins", null, null, null);
    private static readonly MappedGroup ART_LEADS = new(2, "art-leads", StubTeamService.ART, "Art", TeamRole.Lead);

    private readonly StubTeamSourceService _source = new();

    public TeamSourcePageTests()
    {
        Services.AddSingleton<ITeamSourceService>(_source);
        Services.AddSingleton<ITeamService>(new StubTeamService());
    }

    [Theory]
    [InlineData("en", "Team source", "Team memberships are managed in Hasana.", "Use the provider's groups")]
    [InlineData("ar", "مصدر الفرق", "عضويات الفرق تُدار في Hasana.", "استخدام مجموعات المزوّد")]
    public void The_page_speaks_its_language(string code, string title, string status, string switchText)
    {
        UseLanguage(code);

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(status, page.Find("#team-source-status").TextContent.Trim());
        Assert.Equal(switchText, page.Find("#switch-team-source").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Switching_to_the_providers_groups_sends_the_switch()
    {
        UseLanguage("en");
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#switch-team-source").Click();

        Assert.Equal([TeamSource.ProviderGroups], _source.Switches);
    }

    [Fact]
    public void Switching_back_to_Hasana_says_the_memberships_stay()
    {
        UseLanguage("en");
        _source.Settings = _source.Settings with { Source = TeamSource.ProviderGroups };
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal("Team memberships follow the provider's groups at every sign-in, and Hasana does not change them.", page.Find("#team-source-status").TextContent.Trim());
        Assert.Equal("Manage teams in Hasana", page.Find("#switch-team-source").TextContent);
        page.Find("#switch-team-source").Click();

        Assert.Equal([TeamSource.Hasana], _source.Switches);
        Assert.Contains("keeps the memberships", page.Find("#switch-team-source-hint").TextContent);
    }

    [Fact]
    public void The_providers_groups_cannot_be_chosen_without_a_connected_provider()
    {
        UseLanguage("en");
        _source.Settings = _source.Settings with { IsProviderConnected = false };

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.True(page.Find("#switch-team-source").HasAttribute("disabled"));
        Assert.Contains("Connect a sign-in provider", page.Find("#switch-team-source-hint").TextContent);
    }

    [Fact]
    public void Mappings_are_listed_with_their_group_role_and_team_and_can_be_removed()
    {
        UseLanguage("en");
        _source.Settings = _source.Settings with { Mappings = [ADMINS, ART_LEADS] };
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(["directory-admins → Workspace admin", "art-leads → Lead in Art"], page.FindAll("#group-mappings li span.list-col-grow").Select(row => row.TextContent.Trim()));
        page.Find("#remove-mapping-2").Click();

        Assert.Equal([2L], _source.Removals);
    }

    [Fact]
    public void A_mapping_sends_the_group_team_and_role()
    {
        UseLanguage("en");
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#mapping-group").Change("art-leads");
        page.Find("#mapping-team").Change("4");
        page.Find("#mapping-role").Change("1");
        page.Find("form").Submit();

        GroupMappingForm sent = Assert.Single(_source.Mappings);
        Assert.Equal(("art-leads", false, (long?)StubTeamService.RIGGING, TeamRole.Dispatcher), (sent.Group, sent.IsWorkspaceAdmin, sent.TeamId, sent.Role));
    }

    [Fact]
    public void A_group_mapped_to_workspace_admin_needs_no_team()
    {
        UseLanguage("en");
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#mapping-group").Change("directory-admins");
        page.Find("#mapping-is-admin").Change(true);
        Assert.Empty(page.FindAll("#mapping-team"));
        page.Find("form").Submit();

        GroupMappingForm sent = Assert.Single(_source.Mappings);
        Assert.Equal(("directory-admins", true), (sent.Group, sent.IsWorkspaceAdmin));
    }

    [Fact]
    public void A_group_seen_at_a_recent_sign_in_is_picked_into_the_form()
    {
        UseLanguage("en");
        _source.Settings = _source.Settings with { UnmappedGroups = ["engineers", "interns"] };
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(["engineers", "interns"], page.FindAll("#unmapped-groups button").Select(button => button.TextContent));
        page.FindAll("#unmapped-groups button")[1].Click();

        Assert.Equal("interns", page.Find("#mapping-group").GetAttribute("value"));
    }

    [Fact]
    public void Teams_with_no_members_are_shown_with_a_link_to_each()
    {
        UseLanguage("en");
        _source.Settings = _source.Settings with { MemberlessTeams = [new MemberlessTeam(StubTeamService.ENGINEERING, "Engineering")] };

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal("Engineering", page.Find("#memberless-teams a").TextContent);
        Assert.Equal("/teams/4", page.Find("#memberless-teams a").GetAttribute("href"));
    }

    [Fact]
    public void A_refused_change_shows_why()
    {
        UseLanguage("en");
        _source.Settings = _source.Settings with { IsProviderConnected = true };
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();
        _source.Refusal = Refusal.NoAdminGroupMapped;

        page.Find("#switch-team-source").Click();

        Assert.Contains("workspace admin", page.Find("[role=alert]").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES), MemberType = typeof(LocalisedContextBase))]
    public void Every_listed_language_renders_the_page_with_mappings(string code)
    {
        UseLanguage(code);
        _source.Settings = new TeamSourceSettings(TeamSource.ProviderGroups, true, [ADMINS, ART_LEADS], ["interns"], [new MemberlessTeam(StubTeamService.ENGINEERING, "Engineering")]);

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(2, page.FindAll("#group-mappings li").Count);
    }
}
