using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.TeamSources;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class TeamSourcePageTests : LocalisedContextBase
{
    private static readonly MappedGroup ADMINS = new(1, "directory-admins", null, null, null);
    private static readonly MappedGroup ART_LEADS = new(2, "art-leads", DefaultServerAnswers.ART, "Art", TeamRole.Lead);

    private readonly TeamSourceSettings _settings = new(TeamSource.Hasana, true, [], [], [], true, true);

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

    [Theory]
    [InlineData("en", "Use the provider's groups for teams?", "Whoever is in no mapped group loses theirs.")]
    [InlineData("ar", "استخدام مجموعات المزوّد للفرق؟", "ومن ليس في أي مجموعة مربوطة يفقد ما لديه.")]
    public void Switching_to_the_providers_groups_asks_first_and_then_sends_the_switch(string code, string title, string note)
    {
        UseLanguage(code);
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#switch-team-source").Click();
        Assert.Empty(Server.Sent<ITeamSourceService, TeamSourceSwitch>(service => service.SwitchAsync(default!, default)));
        Assert.Contains(title, page.Find("#switch-team-source-dialog").TextContent);
        Assert.Contains(note, page.Find("#switch-team-source-dialog").TextContent);
        page.Find("#switch-team-source-confirm").Click();

        Assert.Equal([TeamSource.ProviderGroups],
            Server.Sent<ITeamSourceService, TeamSourceSwitch>(service => service.SwitchAsync(default!, default)).Select(change => change.Source));
    }

    [Theory]
    [InlineData("en", "If your provider sends people's groups only when they sign in, switching signs out everyone who signed in through it, and ends their agents, within 30 minutes.")]
    [InlineData("ar", "إن كان مزوّدك لا يرسل مجموعات الأشخاص إلا عند تسجيل دخولهم، فالتبديل يُسجّل خروج كل من دخل عبره ويُنهي ارتباطات وكلائه خلال 30 دقيقة.")]
    public void Before_switching_to_the_providers_groups_the_page_says_who_is_signed_out(string code, string hint)
    {
        UseLanguage(code);

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(hint, page.Find("#switch-team-source-hint").TextContent);
    }

    [Theory]
    [InlineData("en", "Switching also signs out everyone who signed in with a password, including you if you did, and ends their agents, within 30 minutes; from then on they sign in through the provider.")]
    [InlineData("ar", "ويُسجّل التبديل أيضًا خروج كل من دخل بكلمة مرور، وأنت منهم إن دخلت بها، ويُنهي ارتباطات وكلائهم خلال 30 دقيقة، ثم يسجّلون الدخول عبر المزوّد.")]
    public void Before_switching_to_the_providers_groups_the_page_says_that_password_sessions_end(string code, string hint)
    {
        UseLanguage(code);

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(hint, page.Find("#switch-team-source-passwords").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Switching_back_to_Hasana_says_the_memberships_stay()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default),
            _settings with { Source = TeamSource.ProviderGroups });
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.SwitchAsync(default!, default),
            _settings with { Source = TeamSource.ProviderGroups });
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal("Team memberships follow the provider's groups at every sign-in and every 30 minutes of use, and Hasana does not change them. When the provider does not send a person's groups again, they sign in again 24 hours after their groups were last read.", page.Find("#team-source-status").TextContent.Trim());
        Assert.Equal("Manage teams in Hasana", page.Find("#switch-team-source").TextContent);
        page.Find("#switch-team-source-confirm").Click();

        Assert.Equal([TeamSource.Hasana],
            Server.Sent<ITeamSourceService, TeamSourceSwitch>(service => service.SwitchAsync(default!, default)).Select(change => change.Source));
        Assert.Contains("keeps the memberships", page.Find("#switch-team-source-hint").TextContent);
        Assert.Empty(page.FindAll("#switch-team-source-passwords"));
    }

    [Fact]
    public void The_providers_groups_cannot_be_chosen_without_a_connected_provider()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default),
            _settings with { IsProviderConnected = false });

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.True(page.Find("#switch-team-source").HasAttribute("disabled"));
        Assert.Contains("Connect a sign-in provider", page.Find("#switch-team-source-hint").TextContent);
    }

    [Fact]
    public void Mappings_are_listed_with_their_group_role_and_team_and_can_be_removed()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default),
            _settings with { Mappings = [ADMINS, ART_LEADS] });
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(["directory-admins → Workspace admin", "art-leads → Lead in Art"], page.FindAll("#group-mappings li span.list-col-grow").Select(row => row.TextContent.Trim()));
        page.Find("#remove-mapping-2").Click();
        Assert.Empty(Server.Sent<ITeamSourceService, long>(service => service.UnmapGroupAsync(0, default)));
        page.Find("#remove-mapping-2-confirm").Click();

        Assert.Equal([2L], Server.Sent<ITeamSourceService, long>(service => service.UnmapGroupAsync(0, default)));
    }

    [Fact]
    public void A_mapping_removed_goes_before_the_server_answers_and_returns_when_that_is_refused()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), _settings with { Mappings = [ADMINS, ART_LEADS] });
        TaskCompletionSource<object?> removing = Server.Hold<ITeamSourceService>(service => service.UnmapGroupAsync(0, default));
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#remove-mapping-2-confirm").Click();

        Assert.Single(page.FindAll("#group-mappings li"));
        removing.SetException(new RefusedException(Refusal.UnknownGroupMapping));
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("#group-mappings li").Count));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en", TeamSource.ProviderGroups, "The group art-leads stops giving its members the role Lead in Art.", "They lose it at their next sign-in")]
    [InlineData("en", TeamSource.Hasana, "The group art-leads stops giving its members the role Lead in Art.", "nobody loses anything today")]
    [InlineData("ar", TeamSource.ProviderGroups, "تتوقف المجموعة art-leads عن منح أعضائها دور قائد في Art.", "يفقدون ذلك عند تسجيل دخولهم التالي")]
    public void Removing_a_mapping_says_which_role_in_which_team_the_group_stops_giving(string code, TeamSource source, string loss, string when)
    {
        UseLanguage(code);
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), _settings with { Source = source, Mappings = [ADMINS, ART_LEADS] });

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#remove-mapping-2").Click();

        string question = page.Find("#remove-mapping-2-dialog").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);
        Assert.Contains(loss, question);
        Assert.Contains(when, question);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "To stay a workspace admin yourself")]
    [InlineData("ar", "لتبقى أنت مسؤولًا عن مساحة العمل")]
    public void An_admin_whose_own_sign_in_brought_no_admin_group_cannot_switch_and_reads_what_to_do(string code, string hint)
    {
        UseLanguage(code);
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), _settings with { IsAskerInAdminGroup = false });

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.True(page.Find("#switch-team-source").HasAttribute("disabled"));
        Assert.Contains(hint, page.Find("#switch-team-source-hint").TextContent);
        Assert.EndsWith($". {page.Find("#switch-team-source-hint a").TextContent}", page.Find("#switch-team-source-hint").TextContent.Trim());
        Assert.Equal(SignInProviderPage.ROUTE, page.Find("#switch-team-source-hint a").GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "The sign-in provider does not let in emails on your domain")]
    [InlineData("ar", "لا يسمح مزوّد تسجيل الدخول بالبريد الذي على نطاقك")]
    public void An_admin_whose_domain_the_provider_does_not_allow_cannot_switch_and_reads_what_to_do(string code, string hint)
    {
        UseLanguage(code);
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), _settings with { IsAskerAllowed = false });

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.True(page.Find("#switch-team-source").HasAttribute("disabled"));
        Assert.Contains(hint, page.Find("#switch-team-source-hint").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Groups show here once")]
    [InlineData("ar", "تظهر المجموعات هنا متى")]
    public void Groups_seen_recently_still_show_after_the_provider_is_disconnected(string code, string empty)
    {
        UseLanguage(code);
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), _settings with { IsProviderConnected = false, UnmappedGroups = ["interns"] });

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal("interns", page.Find("#unmapped-groups button").TextContent);
        Assert.DoesNotContain(empty, page.Markup);
    }

    [Theory]
    [InlineData("en", false, false, "Groups show here once people sign in with a provider.")]
    [InlineData("en", false, true, "Groups show here once people sign in with a provider.")]
    [InlineData("en", true, false, "Groups show here once people sign in with a provider.")]
    [InlineData("en", true, true, "Every group seen recently is mapped.")]
    [InlineData("ar", true, false, "تظهر المجموعات هنا متى سجّل الناس الدخول عبر مزوّد.")]
    public void Every_group_counts_as_mapped_only_with_a_provider_and_a_mapping(string code, bool isConnected, bool isMapped, string text)
    {
        UseLanguage(code);
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), _settings with { IsProviderConnected = isConnected, Mappings = isMapped ? [ADMINS] : [] });

        Assert.Contains(text, Render<TeamSourcePage>().Markup);
    }

    [Fact]
    public void A_retired_team_is_offered_no_mapping()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.Retiring(DefaultServerAnswers.TEAM_LIST, DefaultServerAnswers.ART));

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(["الشخصيات", "Engineering", "Rigging"], page.OptionsOf("mapping-team"));
    }

    [Fact]
    public void A_mapping_sends_the_group_team_and_role()
    {
        UseLanguage("en");
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#mapping-group").Change("art-leads");
        page.Pick("mapping-team", 3);
        page.Find("#mapping-role").Change("1");
        page.Find("#map-group form").Submit();

        GroupMappingForm sent = Assert.Single(Server.Sent<ITeamSourceService, GroupMappingForm>(service => service.MapGroupAsync(default!, default)));
        Assert.Equal(("art-leads", false, (long?)DefaultServerAnswers.RIGGING, TeamRole.Dispatcher), (sent.Group, sent.IsWorkspaceAdmin, sent.TeamId, sent.Role));
    }

    [Theory]
    [InlineData("en", "Choose a team.")]
    [InlineData("ar", "اختر فريقًا.")]
    public void A_mapping_without_a_team_is_refused_beside_the_team_and_keeps_the_group(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#mapping-group").Change("art-leads");
        page.Find("#map-group form").Submit();

        Assert.Equal(refusal, page.Find("#mapping-team-refusal").TextContent);
        Assert.Equal("art-leads", page.Find("#mapping-group").GetAttribute("value"));
        Assert.Empty(Server.Sent<ITeamSourceService, GroupMappingForm>(service => service.MapGroupAsync(default!, default)));
    }

    [Fact]
    public void A_team_deleted_meanwhile_is_refused_beside_the_team_as_gone()
    {
        UseLanguage("en");
        Server.Refuse<ITeamSourceService>(service => service.MapGroupAsync(default!, default), Refusal.UnknownTeam);
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#mapping-group").Change("art-leads");
        page.Pick("mapping-team", 3);
        page.Find("#map-group form").Submit();

        Assert.Equal("This team no longer exists. Reload the page.", page.Find("#mapping-team-refusal").TextContent);
    }

    [Fact]
    public void Why_a_switch_was_refused_goes_once_a_mapping_is_saved()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default), _settings with { IsProviderConnected = true });
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();
        Server.Refuse<ITeamSourceService>(service => service.SwitchAsync(default!, default), Refusal.NoAdminGroupMapped);
        page.Find("#switch-team-source-confirm").Click();
        Assert.NotEmpty(page.FindAll("[role=alert]"));

        page.Find("#mapping-group").Change("admins");
        page.Find("#mapping-is-admin").Change(true);
        page.Find("#map-group form").Submit();

        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void A_group_mapped_to_workspace_admin_needs_no_team()
    {
        UseLanguage("en");
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        page.Find("#mapping-group").Change("directory-admins");
        page.Find("#mapping-is-admin").Change(true);
        Assert.Empty(page.FindAll("#mapping-team"));
        page.Find("#map-group form").Submit();

        GroupMappingForm sent = Assert.Single(Server.Sent<ITeamSourceService, GroupMappingForm>(service => service.MapGroupAsync(default!, default)));
        Assert.Equal(("directory-admins", true), (sent.Group, sent.IsWorkspaceAdmin));
    }

    [Fact]
    public void A_group_seen_at_a_recent_sign_in_is_picked_into_the_form()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default),
            _settings with { UnmappedGroups = ["engineers", "interns"] });
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(["engineers", "interns"], page.FindAll("#unmapped-groups button").Select(button => button.TextContent));
        page.FindAll("#unmapped-groups button")[1].Click();

        Assert.Equal("interns", page.Find("#mapping-group").GetAttribute("value"));
    }

    [Fact]
    public void Teams_with_no_members_are_shown_with_a_link_to_each()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default),
            _settings with { MemberlessTeams = [new MemberlessTeam(DefaultServerAnswers.ENGINEERING, "Engineering")] });

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal("Engineering", page.Find("#memberless-teams a").TextContent);
        Assert.Equal("/teams/4", page.Find("#memberless-teams a").GetAttribute("href"));
    }

    [Fact]
    public void A_refused_change_shows_why()
    {
        UseLanguage("en");
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default),
            _settings with { IsProviderConnected = true });
        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();
        Server.Refuse<ITeamSourceService>(service => service.SwitchAsync(default!, default), Refusal.NoAdminGroupMapped);

        page.Find("#switch-team-source-confirm").Click();

        Assert.Contains("workspace admin", page.Find("[role=alert]").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES), MemberType = typeof(LocalisedContextBase))]
    public void Every_listed_language_renders_the_page_with_mappings(string code)
    {
        UseLanguage(code);
        Server.Answer<ITeamSourceService, TeamSourceSettings>(service => service.GetAsync(default),
            new TeamSourceSettings(TeamSource.ProviderGroups, true, [ADMINS, ART_LEADS], ["interns"], [new MemberlessTeam(DefaultServerAnswers.ENGINEERING, "Engineering")], true, true));

        IRenderedComponent<TeamSourcePage> page = Render<TeamSourcePage>();

        Assert.Equal(2, page.FindAll("#group-mappings li").Count);
    }
}
