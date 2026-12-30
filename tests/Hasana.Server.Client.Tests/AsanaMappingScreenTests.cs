using Bunit;
using Hasana.Application.Import;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class AsanaMappingScreenTests : LocalisedContextBase
{
    private const long ART = DefaultServerAnswers.ART;
    private const long ENGINEERING = DefaultServerAnswers.ENGINEERING;
    private static readonly SignedInPerson LEAD = new(2, "Lina Haddad", false, HasLetterShortcuts: true);
    private static readonly PersonSummary LINA = new(2, "Lina Haddad", "lina@alnoor.example");
    private static readonly DateTimeOffset DECIDED = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    private static readonly ProjectMappingRow AWAITING = new(1, "Spring release", false, "Art", ART, "Art", MappingSignOff.Awaiting, null, null, null, [LINA], false, true);
    private static readonly ProjectMappingRow SENT_BACK = new(2, "Old site", true, "Web", ENGINEERING, "Engineering", MappingSignOff.SentBack, "Wrong team", LINA, DECIDED, [], true, false);
    private static readonly ProjectMappingRow NO_TEAM = new(3, "Brand audit", false, "Brand", null, null, MappingSignOff.Awaiting, null, null, null, [], false, false);

    private static readonly AsanaUserRow NEW_PERSON = new(10, "Noura", "noura@alnoor.example", false, true, PersonArrival.AwaitsInvite, null, false, true);
    private static readonly AsanaUserRow NO_EMAIL = new(11, "Contractor", null, true, true, PersonArrival.Deactivated, null, false, false);
    private static readonly AsanaUserRow JOINS = new(12, "Saad", "saad@alnoor.example", false, true, null, DefaultServerAnswers.SAAD, false, false);

    private static readonly AsanaMappingView ADMIN_VIEW = new([AWAITING, SENT_BACK, NO_TEAM], 3, [new UnmatchedAsanaTeam("Brand", 1)], [NEW_PERSON, NO_EMAIL, JOINS], 3);

    private static readonly AsanaMappingView PORTFOLIO_VIEW = ADMIN_VIEW with { Portfolios = [new PortfolioMappingRow(21, "Launches", ART, "Art"), new PortfolioMappingRow(22, "Tied", null, null)], PortfolioCount = 2 };

    private static readonly AsanaMappingView GOAL_VIEW = ADMIN_VIEW with { GoalTeams = [new GoalTeamMappingRow(31, "Art", ART, "Art"), new GoalTeamMappingRow(32, "Recruiting", null, null)], GoalTeamCount = 2 };

    private AsanaImportView _import = new(new SavedAsanaToken("dddd", "Sara Nasser", DECIDED), new AsanaWorkspace("100", "Alnoor"), [], new CrawlView(CrawlState.Finished, 12, 0, null, null, null, null, true));
    private string _code = "en";

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_sees_each_row_with_its_state_the_unmatched_teams_and_the_people(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code);

        Assert.Equal(Localise("Awaiting sign-off", "بانتظار الموافقة"), page.Find("#mapping-state-1").TextContent.Trim());
        Assert.Equal(Localise("Sent back", "أُعيد"), page.Find("#mapping-state-2").TextContent.Trim());
        Assert.Equal("Wrong team", page.Find("#mapping-note-2").TextContent.Trim());
        Assert.Contains("Brand audit", page.Find("#mapping-3").TextContent);
        Assert.Contains("Brand", page.Find("#asana-unmatched-teams").TextContent);
        Assert.NotNull(page.Find("#arrival-10"));
        Assert.Empty(page.FindAll("#arrival-11, #arrival-12"));
        Assert.Contains("noura@alnoor.example", page.Find("#asana-user-10").TextContent);
        Assert.Empty(page.FindAll("#sign-off-2, #sign-off-3"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_sees_why_a_user_of_unknown_membership_arrives_deactivated_while_they_can_still_choose(string code)
    {
        AsanaUserRow unknown = NEW_PERSON with { Arrival = PersonArrival.Deactivated, IsMembershipUnknown = true };
        AsanaMappingView view = ADMIN_VIEW with { Users = [unknown, JOINS with { IsMembershipUnknown = true }] };

        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, view);

        string reason = Localise("so they arrive deactivated unless you choose otherwise", "فيصل معطَّلًا ما لم تختر غير ذلك");
        Assert.Equal(Localise("Membership unknown", "العضوية غير معروفة"), Assert.Single(page.FindAll("#asana-user-10 .badge")).TextContent);
        Assert.Contains(reason, page.Find("#asana-user-10").TextContent);
        Assert.NotNull(page.Find("#arrival-10"));
        Assert.Single(page.FindAll("#asana-user-12 .badge-warning"));
        Assert.DoesNotContain(reason, page.Find("#asana-user-12").TextContent);
        AssertFitsAPhone(page);

        IRenderedComponent<ImportPage> closed = ShowAsAdmin(code, view with { IsClosed = true });
        Assert.DoesNotContain(reason, closed.Find("#asana-user-10").TextContent);
    }

    [Fact]
    public void A_retired_team_is_offered_only_where_a_row_already_has_it()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.Retiring(DefaultServerAnswers.TEAM_LIST, ENGINEERING));

        IRenderedComponent<ImportPage> page = ShowAsAdmin("en");

        Assert.Contains("Engineering", page.OptionsOf($"mapping-team-{SENT_BACK.ProjectId}"));
        Assert.DoesNotContain("Engineering", page.OptionsOf($"mapping-team-{NO_TEAM.ProjectId}"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_changes_a_team_makes_a_team_and_chooses_how_a_person_arrives(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code);

        page.Pick("mapping-team-3", 2);
        page.Find("#create-team-Brand").Click();
        page.Find("#arrival-10").Change("0");

        ProjectTeamChoice team = Assert.Single(Server.Sent<IAsanaMappingService, ProjectTeamChoice>(service => service.ChangeTeamAsync(default!, default)));
        Assert.Equal((3L, (long?)DefaultServerAnswers.ENGINEERING), (team.ProjectId, team.TeamId));
        Assert.Equal("Brand", Assert.Single(Server.Sent<IAsanaMappingService, NewMappedTeamForm>(service => service.CreateTeamAsync(default!, default))).AsanaTeamName);
        UserArrivalChoice arrival = Assert.Single(Server.Sent<IAsanaMappingService, UserArrivalChoice>(service => service.ChooseArrivalAsync(default!, default)));
        Assert.Equal((10L, PersonArrival.AwaitsSignIn), (arrival.UserId, arrival.Arrival));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_changes_the_kind_of_any_row_and_a_lead_of_the_rows_they_sign(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code);
        Assert.Equal([Localise("Delivery project", "مشروع تسليم"), Localise("Backlog", "قائمة الأعمال المؤجلة")], page.FindAll("#mapping-kind-3 option").Select(option => option.TextContent));
        page.Find("#mapping-kind-3").Change("1");
        ProjectKindChoice byAdmin = Assert.Single(Server.Sent<IAsanaMappingService, ProjectKindChoice>(service => service.ChangeKindAsync(default!, default)));
        Assert.Equal((3L, ProjectKind.Backlog), (byAdmin.ProjectId, byAdmin.Kind));

        ProjectMappingRow signed = AWAITING with { Kind = ProjectKind.Backlog };
        ProjectMappingRow another = SENT_BACK with { Kind = ProjectKind.Backlog };
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), new AsanaMappingView([signed, another], 2, [], [], 0));
        IRenderedComponent<ImportPage> ofLead = Render<ImportPage>(parameters => parameters.AddCascadingValue(LEAD));
        ofLead.WaitForAssertion(() => Assert.Equal("1", ofLead.Find("#mapping-kind-1").GetAttribute("value")));
        Assert.Empty(ofLead.FindAll("#mapping-kind-2"));
        Assert.Equal(Localise("Backlog", "قائمة الأعمال المؤجلة"), ofLead.Find("#mapping-kind-name-2").TextContent);
        ofLead.Find("#mapping-kind-1").Change("0");

        ProjectKindChoice byLead = Server.Sent<IAsanaMappingService, ProjectKindChoice>(service => service.ChangeKindAsync(default!, default))[^1];
        Assert.Equal((1L, ProjectKind.Delivery), (byLead.ProjectId, byLead.Kind));
        AssertFitsAPhone(ofLead);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_sees_the_team_of_each_portfolio_and_chooses_one_for_a_portfolio_with_none(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, PORTFOLIO_VIEW);

        Assert.Equal(Localise("Portfolios and teams", "المحافظ والفرق"), page.Find("#asana-portfolios h2").TextContent.Trim());
        Assert.Equal("Art", page.PickedIn("portfolio-team-21"));
        Assert.Empty(page.FindAll("#portfolio-mapping-21 .badge-warning, #show-more-portfolios"));
        Assert.Equal(Localise("No team", "بلا فريق"), page.Find("#portfolio-mapping-22 .badge-warning").TextContent);
        page.Pick("portfolio-team-22", 2);

        PortfolioTeamChoice choice = Assert.Single(Server.Sent<IAsanaMappingService, PortfolioTeamChoice>(service => service.ChangePortfolioTeamAsync(default!, default)));
        Assert.Equal((22L, (long?)ENGINEERING), (choice.PortfolioId, choice.TeamId));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_refused_choice_of_a_portfolio_team_is_shown(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, PORTFOLIO_VIEW);
        Server.Refuse<IAsanaMappingService, AsanaMappingView>(service => service.ChangePortfolioTeamAsync(default!, default), Refusal.ImportClosed);

        page.Pick("portfolio-team-22", 2);

        page.WaitForAssertion(() => Assert.NotEmpty(page.Find("[role=alert]").TextContent.Trim()));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_reads_the_next_page_of_portfolios_while_more_exist(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, PORTFOLIO_VIEW with { PortfolioCount = 3 });

        page.Find("#show-more-portfolios").Click();

        AsanaMappingQuery asked = Server.Sent<IAsanaMappingService, AsanaMappingQuery>(service => service.GetAsync(default!, default))[^1];
        Assert.Equal((1, 2, 1), (asked.ProjectPages, asked.PortfolioPages, asked.UserPages));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_portfolios_are_read_only_once_the_import_is_closed_and_absent_when_the_crawl_has_none(string code)
    {
        IRenderedComponent<ImportPage> closed = ShowAsAdmin(code, PORTFOLIO_VIEW with { IsClosed = true });
        Assert.Contains("Art", closed.Find("#portfolio-mapping-21").TextContent);
        Assert.Empty(closed.FindAll("#asana-portfolios select"));

        Assert.Empty(ShowAsAdmin(code).FindAll("#asana-portfolios"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_portfolios_keep_their_teams_while_an_import_runs_and_go_once_the_bulk_import_is_kept(string code)
    {
        ImportLoadView load = new(ImportLoadKind.Bulk, ImportLoadState.Running, 1, 0, DECIDED, null, default);

        _import = _import with { Load = load };
        IRenderedComponent<ImportPage> running = ShowAsAdmin(code, PORTFOLIO_VIEW);
        Assert.All(running.FindAll("#asana-portfolios .property-button"), picker => Assert.True(picker.HasAttribute("disabled")));
        Assert.Equal("Art", running.PickedIn("portfolio-team-21"));

        _import = _import with { HasBulkImport = true, Load = load with { State = ImportLoadState.Finished, IsKept = true } };
        Assert.Empty(ShowAsAdmin(code, PORTFOLIO_VIEW).FindAll("#asana-portfolios"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_sees_the_team_of_each_Goal_team_row_reads_more_and_chooses_one_for_a_row_with_none(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, GOAL_VIEW with { GoalTeamCount = 3 });

        Assert.Equal(Localise("Goals and teams", "الأهداف والفرق"), page.Find("#asana-goal-teams h2").TextContent.Trim());
        Assert.Equal("Art", page.PickedIn("goal-team-team-31"));
        Assert.Empty(page.FindAll("#goal-team-mapping-31 .badge-warning, #asana-portfolios"));
        Assert.Equal(Localise("No team", "بلا فريق"), page.Find("#goal-team-mapping-32 .badge-warning").TextContent);
        page.Find("#show-more-goal-teams").Click();
        Assert.Equal(2, Server.Sent<IAsanaMappingService, AsanaMappingQuery>(service => service.GetAsync(default!, default))[^1].GoalTeamPages);
        page.Pick("goal-team-team-32", 2);

        GoalTeamChoice choice = Assert.Single(Server.Sent<IAsanaMappingService, GoalTeamChoice>(service => service.ChangeGoalTeamAsync(default!, default)));
        Assert.Equal((32L, (long?)ENGINEERING), (choice.GoalTeamId, choice.TeamId));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_Goal_team_rows_keep_their_teams_while_an_import_runs_and_go_once_the_bulk_import_is_kept(string code)
    {
        ImportLoadView load = new(ImportLoadKind.Bulk, ImportLoadState.Running, 1, 0, DECIDED, null, default);

        _import = _import with { Load = load };
        IRenderedComponent<ImportPage> running = ShowAsAdmin(code, GOAL_VIEW);
        Assert.All(running.FindAll("#asana-goal-teams .property-button"), picker => Assert.True(picker.HasAttribute("disabled")));

        _import = _import with { HasBulkImport = true, Load = load with { State = ImportLoadState.Finished, IsKept = true } };
        Assert.Empty(ShowAsAdmin(code, GOAL_VIEW).FindAll("#asana-goal-teams"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Each_team_picker_and_Show_more_button_is_named_by_its_row_or_section(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, PORTFOLIO_VIEW with { GoalTeams = GOAL_VIEW.GoalTeams, ProjectCount = 9, PortfolioCount = 9, GoalTeamCount = 9, UserCount = 9 });

        Assert.Equal(
            [Localise("Team for the project Spring release", "فريق المشروع Spring release"), Localise("Team for the portfolio Launches", "فريق المحفظة Launches"), Localise("Team for the goals of Art", "الفريق الذي تذهب إليه أهداف Art")],
            new[] { "mapping-team-1", "portfolio-team-21", "goal-team-team-31" }.Select(id => Plain(page.LabelOf(id))));
        Assert.Equal(Localise("Show more: Goals and teams", "عرض المزيد: الأهداف والفرق"), Plain(page.Find("#show-more-goal-teams").GetAttribute("aria-label")));
        string?[] names = page.FindAll("[id^=show-more-]").Select(button => button.GetAttribute("aria-label")).ToArray();
        Assert.Equal((4, 4), (names.Length, names.Distinct().Count()));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_portfolio_Asana_does_not_show_says_so_and_not_that_it_waits_for_a_team(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, PORTFOLIO_VIEW with { Portfolios = [new PortfolioMappingRow(22, "Hidden", null, null) { IsUnavailable = true }], PortfolioCount = 1 });

        Assert.Equal(Localise("Asana does not show it", "لا تعرضه Asana"), page.Find("#portfolio-mapping-22 .badge-warning").TextContent);
        Assert.False(page.Find("#portfolio-team-22").HasAttribute("disabled"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_closed_import_shows_the_mapping_as_it_stands_and_changes_nothing(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, ADMIN_VIEW with { IsClosed = true });

        Assert.Contains("Spring release", page.Find("#mapping-1").TextContent);
        Assert.Contains("Art", page.Find("#mapping-1").TextContent);
        Assert.Empty(page.FindAll("#mapping-team-1, #mapping-kind-1, #sign-off-1, #create-team-Brand, #asana-unmatched-teams, #arrival-10"));
        Assert.Equal(Localise("Delivery project", "مشروع تسليم"), page.Find("#mapping-kind-name-1").TextContent);
        Assert.Contains("noura@alnoor.example", page.Find("#asana-user-10").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_lead_who_is_not_an_admin_sees_only_the_rows_they_sign_and_signs_one_off(string code)
    {
        UseLanguage(code);
        AsanaMappingView view = new([AWAITING], 1, [], [], 0) { AwaitingCount = 1 };
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.SignOffAsync(default!, default), view);

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(LEAD));
        page.WaitForAssertion(() => Assert.NotNull(page.Find("#mapping-1")));
        page.Find("#sign-off-1").Click();

        Assert.Equal(1L, Assert.Single(Server.Sent<IAsanaMappingService, ProjectSignOff>(service => service.SignOffAsync(default!, default))).ProjectId);
        Assert.Empty(page.FindAll("#asana-token, #asana-people, #asana-unmatched-teams, #start-crawl, #mapping-team-1"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_lead_sends_a_row_back_with_a_note(string code)
    {
        UseLanguage(code);
        AsanaMappingView view = new([AWAITING], 1, [], [], 0);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.SendBackAsync(default!, default), view);
        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(LEAD));
        page.WaitForAssertion(() => Assert.NotNull(page.Find("#send-back-1-form")));

        page.Find("#send-back-note-1").Change("Wrong team");
        page.Find("#send-back-1-form").Submit();

        ProjectSendBack sent = Assert.Single(Server.Sent<IAsanaMappingService, ProjectSendBack>(service => service.SendBackAsync(default!, default)));
        Assert.Equal((1L, "Wrong team"), (sent.ProjectId, sent.Note));
    }

    [Theory]
    [InlineData("en", "Nothing awaits your sign-off now.")]
    [InlineData("ar", "لا شيء ينتظر موافقتك الآن.")]
    public void A_lead_with_no_rows_left_is_told_that_nothing_awaits_them(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), new AsanaMappingView([], 0, [], [], 0));

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(LEAD));

        page.WaitForAssertion(() => Assert.Equal(words, page.Find("#asana-mapping p.text-muted:last-of-type").TextContent.Trim()));
        Assert.Empty(page.FindAll("[role=alert], #asana-mapping-hint"));
    }

    [Theory]
    [InlineData("en", 1, 1, "These projects wait for your sign-off.")]
    [InlineData("en", 0, 1, "No project waits for you now.")]
    [InlineData("en", 0, 0, "All your projects are signed off.")]
    [InlineData("ar", 1, 1, "هذه المشاريع بانتظار موافقتك.")]
    [InlineData("ar", 0, 1, "لا مشروع ينتظرك الآن.")]
    [InlineData("ar", 0, 0, "وافقت على كل مشاريعك.")]
    public void A_lead_is_told_whether_any_row_waits_and_signs_off_only_rows_not_signed_off(string code, int awaiting, int sentBack, string words)
    {
        UseLanguage(code);
        ProjectMappingRow signed = AWAITING with { SignOff = MappingSignOff.SignedOff, DecidedBy = LINA, DecidedAt = DECIDED };
        ProjectMappingRow returned = SENT_BACK with { CanSignOff = true };
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), new AsanaMappingView([signed, returned], 3, [], [], 0) { AwaitingCount = awaiting, SentBackCount = sentBack });

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(LEAD));

        page.WaitForAssertion(() => Assert.StartsWith(words, page.Find("#asana-mapping-hint").TextContent));
        Assert.Empty(page.FindAll("#sign-off-1"));
        Assert.NotNull(page.Find("#send-back-1"));
        Assert.NotNull(page.Find("#sign-off-2"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_reads_the_next_page_of_rows_and_of_people_while_more_exist(string code)
    {
        IRenderedComponent<ImportPage> page = ShowAsAdmin(code, new AsanaMappingView([AWAITING], 2, [], [NEW_PERSON], 2));

        page.Find("#show-more-projects").Click();
        page.Find("#show-more-users").Click();

        IReadOnlyList<AsanaMappingQuery> asked = Server.Sent<IAsanaMappingService, AsanaMappingQuery>(service => service.GetAsync(default!, default));
        Assert.Equal((2, 2), (asked[^1].ProjectPages, asked[^1].UserPages));
    }

    [Theory]
    [InlineData("en", "Only a workspace admin can do this.")]
    [InlineData("ar", "لا يستطيع ذلك إلا مسؤول مساحة العمل.")]
    public void A_person_with_no_row_to_sign_is_told_the_page_is_not_theirs(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), Refusal.NotWorkspaceAdmin);

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(LEAD));

        page.WaitForAssertion(() => Assert.Equal(refusal, page.Find("[role=alert]").TextContent.Trim()));
        Assert.Empty(page.FindAll("li"));
    }

    private IRenderedComponent<ImportPage> ShowAsAdmin(string code, AsanaMappingView? view = null)
    {
        view ??= ADMIN_VIEW;
        _code = code;
        UseLanguage(code);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), _import);
        Server.Answer<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default), [new AsanaWorkspace("100", "Alnoor")]);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.GetAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.ChangeTeamAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.ChangeKindAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.ChangePortfolioTeamAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.ChangeGoalTeamAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.CreateTeamAsync(default!, default), view);
        Server.Answer<IAsanaMappingService, AsanaMappingView>(service => service.ChooseArrivalAsync(default!, default), view);
        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
        page.WaitForAssertion(() => Assert.NotNull(page.Find("#mapping-1")));
        return page;
    }

    private static string? Plain(string? text) => text?.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private string Localise(string english, string arabic) => _code == "ar" ? arabic : english;
}
