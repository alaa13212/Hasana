using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Selecting;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class PortfolioScreenTests : LocalisedContextBase
{
    private const long LAUNCHES = 70;
    private const long SPRING = 71;
    private const string NESTED_ROWS = "tr[id^=portfolio-portfolio-]";
    private const string PROJECT_ROWS = "tr[id^=portfolio-project-]";

    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserSelecting _mouse = new();

    public PortfolioScreenTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserSelecting>(_mouse);
    }

    [Theory]
    [InlineData("en", "Portfolios", "Art", "Private")]
    [InlineData("ar", "المحافظ", "Art", "خاص")]
    public void The_portfolios_list_links_each_portfolio_with_its_team_and_marks_a_private_one(string code, string heading, string owner, string marker)
    {
        UseLanguage(code);

        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        Assert.Equal(heading, page.Find("h1").TextContent.Trim());
        Assert.Equal("خارطة الطريق", page.Find("#portfolios li:nth-child(1) a bdi[dir=auto]").TextContent);
        Assert.Equal(PortfolioLink.PathOf(DefaultServerAnswers.ROADMAP), page.Find("#portfolios li:nth-child(1) a").GetAttribute("href"));
        Assert.Equal(owner, page.Find("#portfolios li:nth-child(1) .portfolio-owner").TextContent);
        Assert.Empty(page.FindAll("#portfolios li:nth-child(1) .badge-ghost"));
        Assert.Equal(marker, page.Find("#portfolios li:nth-child(2) .badge-ghost").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_portfolios_list_follows_a_change_in_a_listed_portfolio(string code)
    {
        UseLanguage(code);
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero));
        Services.AddSingleton<TimeProvider>(clock);
        PortfolioSummary roadmap = DefaultServerAnswers.PORTFOLIOS[0] with { Rollup = new PortfolioRollup(3, 0, 0, null) { ProjectCount = 3 } };
        Server.Answer<IPortfolioService, IReadOnlyList<PortfolioSummary>>(service => service.GetPortfoliosAsync(default), [roadmap]);
        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();
        LiveItem listed = new(LiveItemKind.Portfolio, roadmap.Id);
        Assert.Equal([LiveItem.PortfolioList, listed], _feed.Watching);
        string before = page.Find("#portfolios .status-mix-words").TextContent;
        Server.Answer<IPortfolioService, IReadOnlyList<PortfolioSummary>>(service => service.GetPortfoliosAsync(default),
            [roadmap with { Rollup = new PortfolioRollup(2, 1, 0, null) { ProjectCount = 3 } }]);

        _ = page.InvokeAsync(() => _feed.RaiseAsync(listed));
        clock.Advance(TimeSpan.FromSeconds(6));

        page.WaitForAssertion(() => Assert.NotEqual(before, page.Find("#portfolios .status-mix-words").TextContent));
    }

    [Theory]
    [InlineData("en", "2 On track, 1 At risk")]
    [InlineData("ar", "2 على المسار، 1 معرّض للخطر")]
    public void The_portfolios_list_says_in_words_how_the_projects_are_going(string code, string words)
    {
        UseLanguage(code);
        PortfolioSummary roadmap = DefaultServerAnswers.PORTFOLIOS[0] with { Rollup = new PortfolioRollup(2, 1, 0, null) { ProjectCount = 3 } };
        Server.Answer<IPortfolioService, IReadOnlyList<PortfolioSummary>>(service => service.GetPortfoliosAsync(default), [roadmap]);

        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        Assert.Equal(words, page.Find("#portfolios .status-mix-words").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Only_a_lead_sees_Create_portfolio_and_picks_among_the_teams_they_lead()
    {
        UseLanguage("en");
        Assert.Empty(Render<PortfoliosPage>().FindAll("#create-portfolio-open, #portfolio-name"));
        LeadArt();

        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        Assert.Equal(["Art"], page.OptionsOf("portfolio-team"));
    }

    [Fact]
    public void The_only_team_someone_leads_is_picked_as_the_form_opens()
    {
        UseLanguage("en");
        LeadArt();
        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        page.Find("#create-portfolio-open").Click();

        Assert.Equal("Art", page.PickedIn("portfolio-team"));
    }

    [Fact]
    public void A_retired_team_is_offered_no_new_portfolio()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.Lead)), DefaultServerAnswers.ART));

        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        Assert.Equal(["الشخصيات", "Engineering", "Rigging"], page.OptionsOf("portfolio-team"));
    }

    [Theory]
    [InlineData("en", "Create portfolio", "Portfolio name")]
    [InlineData("ar", "إنشاء محفظة", "اسم المحفظة")]
    public void Creating_a_private_portfolio_sends_its_name_team_and_members_and_opens_it(string code, string create, string name)
    {
        UseLanguage(code);
        LeadArt();
        IRenderedComponent<PortfoliosPage> page = Render<PortfoliosPage>();

        Assert.Equal(create, page.Find("#create-portfolio-form button[type=submit]").TextContent);
        Assert.Equal(name, page.Find("label[for=portfolio-name]").TextContent);
        page.Find("#portfolio-name").Change("Roadmap");
        page.Pick("portfolio-team", 0);
        page.Find("#portfolio-visibility").Change(((int)ItemVisibility.Private).ToString(System.Globalization.CultureInfo.InvariantCulture));
        page.Find("#create-portfolio-form").Submit();

        NewPortfolioForm sent = Assert.Single(Server.Sent<IPortfolioService, NewPortfolioForm>(service => service.CreatePortfolioAsync(default!, default)));
        Assert.Equal(("Roadmap", (long?)DefaultServerAnswers.ART, ItemVisibility.Private), (sent.Name, sent.TeamId, sent.Visibility));
        Assert.EndsWith(PortfolioLink.PathOf(DefaultServerAnswers.ROADMAP), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "4 of 10 tasks completed", "At risk", "Late", "Open tasks", "3 in the last 14 days", "40 days")]
    [InlineData("ar", "اكتمل 4 من 10 من المهام", "معرّض للخطر", "متأخر", "المهام المفتوحة", "3 خلال آخر 14 يومًا", "40 يومًا")]
    public void A_Delivery_row_shows_progress_status_and_a_late_finish_in_red_and_a_Backlog_row_its_flow(
        string code, string progress, string status, string late, string open, string throughput, string age)
    {
        UseLanguage(code);

        IRenderedComponent<PortfolioPage> page = Show();

        string delivery = $"#portfolio-project-{DefaultServerAnswers.LAUNCH}";
        Assert.Contains(progress, page.Find($"{delivery} .headline-progress").TextContent, StringComparison.Ordinal);
        Assert.Equal(status, page.Find($"{delivery} .status-badge").TextContent);
        Assert.NotEmpty(page.FindAll($"{delivery} [data-fact=dates] .text-error"));
        Assert.Equal(late, page.Find($"{delivery} .project-late").TextContent);
        string backlog = $"#portfolio-project-{DefaultServerAnswers.IDEAS}";
        Assert.Contains(open, page.Find($"{backlog} .headline-open").TextContent, StringComparison.Ordinal);
        Assert.Contains("7", page.Find($"{backlog} .headline-open").TextContent, StringComparison.Ordinal);
        Assert.Contains(throughput, page.Find($"{backlog} .headline-throughput").TextContent, StringComparison.Ordinal);
        Assert.Contains(age, page.Find($"{backlog} .headline-oldest").TextContent, StringComparison.Ordinal);
        Assert.Equal("Fix the roof", page.Find($"{backlog} .headline-oldest a bdi").TextContent);
        Assert.Equal(ProjectLink.OverviewTaskPathOf(DefaultServerAnswers.IDEAS, 31), page.Find($"{backlog} .headline-oldest a").GetAttribute("href"));
        Assert.Equal(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH), page.Find($"{delivery} a.row-link").GetAttribute("href"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "40 days")]
    [InlineData("ar", "40 يومًا")]
    public void A_Backlog_row_shows_an_oldest_task_the_reader_may_not_read_by_its_age_alone(string code, string age)
    {
        UseLanguage(code);
        PortfolioProjectRow hidden = DefaultServerAnswers.IDEAS_ROW with
        {
            Headline = DefaultServerAnswers.IDEAS_HEADLINE with { Backlog = new BacklogHealth(1, new OldestOpenTask(40, null, null), 0, 14) },
        };
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { Projects = [hidden] });

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(age, page.Find(".headline-oldest .headline-value").TextContent);
        Assert.Empty(page.FindAll(".headline-oldest a"));
    }

    [Theory]
    [InlineData("en", "Show completed (1)")]
    [InlineData("ar", "إظهار المكتملة (1)")]
    public void A_completed_Delivery_project_waits_behind_Show_completed(string code, string toggle)
    {
        UseLanguage(code);
        PortfolioProjectRow done = DefaultServerAnswers.LAUNCH_ROW with { ProjectId = 9, Headline = DefaultServerAnswers.LAUNCH_HEADLINE with { IsCompleted = true, IsLate = false } };
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { Projects = [.. DefaultServerAnswers.ROADMAP_DETAIL.Projects, done] });
        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(2, page.FindAll(PROJECT_ROWS).Count);
        page.Find("#display-button").Click();
        Assert.Contains(toggle, page.Find("label[for=show-completed-projects]").TextContent, StringComparison.Ordinal);
        page.Find("#show-completed-projects").Change(true);

        Assert.Equal(3, page.FindAll(PROJECT_ROWS).Count);
        Assert.NotEmpty(page.FindAll("#portfolio-project-9 .headline-completed"));
    }

    [Theory]
    [InlineData("en", "Copy link", "Remove")]
    [InlineData("ar", "نسخ الرابط", "إزالة")]
    public async Task A_right_click_on_a_project_opens_what_can_be_done_with_it(string code, string copy, string remove)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();

        await page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace($"portfolio-project-{DefaultServerAnswers.IDEAS}", 10, 10)));

        Assert.Equal([copy, remove], page.FindAll($"#{RowMenu.ID} > button.btn").Select(button => button.TextContent.Trim()));
        Assert.Equal(ProjectLink.OverviewPathOf(DefaultServerAnswers.IDEAS), page.Find("#row-menu-OpenInNewTab").GetAttribute("href"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_editor_adds_a_project_the_portfolio_does_not_list_and_removes_one()
    {
        UseLanguage("en");
        ProjectSummary summer = new(3, "Summer", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.ART, "Art");
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), [.. DefaultServerAnswers.PROJECTS, summer]);
        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal("Summer", page.OptionsOf("add-to-portfolio")[0]);
        TaskCompletionSource<object?> adding = Server.Hold<IPortfolioService>(service => service.ChangeItemsAsync(default!, default));
        page.Pick("add-to-portfolio", 0);
        Assert.NotEmpty(page.FindAll("#portfolio-project-3"));
        adding.SetResult(null);
        page.Find($"#remove-portfolio-project-{DefaultServerAnswers.IDEAS}").Click();

        page.WaitForAssertion(() => Assert.Equal(2, Changed().Count));
        IReadOnlyList<PortfolioItemsForm> sent = Changed();
        Assert.Equal([(DefaultServerAnswers.ROADMAP, [3L], [])], sent.Select(form => (form.PortfolioId, form.AddedProjectIds, form.RemovedProjectIds)).Take(1));
        Assert.Equal([DefaultServerAnswers.IDEAS], sent[1].RemovedProjectIds);
    }

    [Theory]
    [InlineData("en", "2 On track, 1 At risk", "3 projects")]
    [InlineData("ar", "2 على المسار، 1 معرّض للخطر", "3 مشاريع")]
    public void A_nested_row_shows_its_rollup_and_opens_in_place_with_what_it_lists(string code, string standings, string projects)
    {
        UseLanguage(code);
        AnswerNested();
        IRenderedComponent<PortfolioPage> page = Show();

        string row = $"#portfolio-portfolio-{LAUNCHES}";
        Assert.Equal(standings, page.Find($"{row} [role=img]").GetAttribute("aria-label"));
        Assert.Equal(projects, page.Find($"{row} [data-fact=progress] .portfolio-cell").TextContent.Trim());
        Assert.NotEmpty(page.FindAll($"{row} [data-fact=dates] .rollup-finish"));
        Assert.Equal(PortfolioLink.PathWithTrailOf(LAUNCHES, [DefaultServerAnswers.ROADMAP]), page.Find($"{row} a.row-link").GetAttribute("href"));
        Assert.Contains("portfolio-open", page.Find($"#portfolio-open-{LAUNCHES}").ClassList);
        page.Find($"#portfolio-open-{LAUNCHES}").Click();

        Assert.Equal("true", page.Find($"#portfolio-open-{LAUNCHES}").GetAttribute("aria-expanded"));
        Assert.Equal("Spring", page.Find($"{row} ~ #nested-{LAUNCHES}-project-{SPRING}.is-nested a.row-link bdi").TextContent);
        Assert.Contains(new LiveItem(LiveItemKind.Portfolio, LAUNCHES), _feed.Watching);
        Assert.Empty(page.FindAll($".is-nested [id^=remove-portfolio-project-]"));
        page.Find($"#portfolio-open-{LAUNCHES}").Click();
        Assert.Empty(page.FindAll(".is-nested"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_editor_nests_a_portfolio_that_is_neither_this_one_nor_listed_and_removes_one()
    {
        UseLanguage("en");
        AnswerNested();
        IRenderedComponent<PortfolioPage> page = Show();

        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), []);
        Assert.Equal(["Hiring"], page.OptionsOf("add-to-portfolio"));
        TaskCompletionSource<object?> adding = Server.Hold<IPortfolioService>(service => service.ChangeItemsAsync(default!, default));
        page.Pick("add-to-portfolio", 0);
        Assert.NotEmpty(page.FindAll("#portfolio-portfolio-52"));
        adding.SetResult(null);
        page.Find($"#remove-portfolio-portfolio-{LAUNCHES}").Click();

        page.WaitForAssertion(() => Assert.Equal(2, Changed().Count));
        IReadOnlyList<PortfolioItemsForm> sent = Changed();
        Assert.Equal([52L], sent[0].AddedPortfolioIds);
        Assert.Equal([LAUNCHES], sent[1].RemovedPortfolioIds);
    }

    [Theory]
    [InlineData("en", "A portfolio cannot list itself")]
    [InlineData("ar", "لا يمكن أن تدرج المحفظة نفسها")]
    public void Nesting_a_portfolio_that_lists_this_one_shows_why_it_is_refused(string code, string reason)
    {
        UseLanguage(code);
        Server.Refuse<IPortfolioService>(service => service.ChangeItemsAsync(default!, default), Refusal.PortfolioCycle);
        IRenderedComponent<PortfolioPage> page = Show();

        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), []);
        int listed = page.FindAll(NESTED_ROWS).Count;
        page.Pick("add-to-portfolio", 0);

        page.WaitForAssertion(() => Assert.Equal(listed, page.FindAll(NESTED_ROWS).Count));
        Assert.StartsWith(reason, page.Find("[role=alert]").TextContent.Trim(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "No projects or portfolios in this portfolio yet.")]
    [InlineData("ar", "لا توجد مشاريع أو محافظ في هذه المحفظة بعد.")]
    public void An_empty_portfolio_says_it_lists_nothing_yet(string code, string empty)
    {
        UseLanguage(code);
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { Projects = [] });

        Assert.Equal(empty, Show().Find("#portfolio-empty").TextContent);
    }

    [Theory]
    [InlineData("en", "This portfolio lists 3 items you can't see.")]
    [InlineData("ar", "تدرج هذه المحفظة 3 عناصر لا يمكنك رؤيتها.")]
    public void A_portfolio_whose_items_are_all_hidden_says_so_rather_than_that_it_is_empty(string code, string hidden)
    {
        UseLanguage(code);
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { Projects = [], HiddenItemCount = 3 });

        Assert.Equal(hidden, Show().Find("#portfolio-empty").TextContent);
    }

    [Theory]
    [InlineData("en", "Every project in this portfolio is completed.")]
    [InlineData("ar", "كل المشاريع في هذه المحفظة مكتملة.")]
    public void A_portfolio_listing_only_completed_projects_says_so_until_they_are_shown(string code, string completed)
    {
        UseLanguage(code);
        PortfolioProjectRow done = DefaultServerAnswers.LAUNCH_ROW with { ProjectId = 9, Headline = DefaultServerAnswers.LAUNCH_HEADLINE with { IsCompleted = true, IsLate = false } };
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { Projects = [done], HiddenItemCount = 1 });
        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(completed, page.Find("#portfolio-empty").TextContent);
        page.Find("#show-hidden-tasks").Click();
        Assert.Empty(page.FindAll("#portfolio-empty"));
        Assert.Single(page.FindAll(PROJECT_ROWS));
    }

    [Theory]
    [InlineData("en", "Portfolios")]
    [InlineData("ar", "المحافظ")]
    public void A_nested_portfolio_opened_from_its_parent_leads_back_to_it(string code, string list)
    {
        UseLanguage(code);
        AnswerNested();
        Server.Answer<IPortfolioService, long, PortfolioSummary>(service => service.GetPortfolioSummaryAsync(0, default),
            id => new PortfolioSummary(id, "Roadmap", ItemVisibility.Public, DefaultServerAnswers.ART, "Art"));

        IRenderedComponent<PortfolioPage> page = ShowOpenedFromRoadmap();

        Assert.Equal([list, "Roadmap"], page.FindAll(".breadcrumbs a").Select(crumb => crumb.TextContent));
        Assert.Equal([PortfoliosPage.ROUTE, PortfolioLink.PathOf(DefaultServerAnswers.ROADMAP)], page.FindAll(".breadcrumbs a").Select(crumb => crumb.GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_portfolio_opened_from_one_the_reader_may_not_read_names_no_parent()
    {
        UseLanguage("en");
        AnswerNested();
        Server.Refuse<IPortfolioService>(service => service.GetPortfolioSummaryAsync(0, default), Refusal.UnknownPortfolio);

        IRenderedComponent<PortfolioPage> page = ShowOpenedFromRoadmap();

        Assert.NotEmpty(page.FindAll("h1"));
        Assert.Equal(PortfoliosPage.ROUTE, Assert.Single(page.FindAll(".breadcrumbs a")).GetAttribute("href"));
    }

    [Fact]
    public void A_reader_who_may_not_change_the_portfolio_gets_no_editing_controls()
    {
        UseLanguage("en");
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { CanEdit = false });

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Empty(page.FindAll("#add-to-portfolio, #rename-portfolio-open, [id^=remove-portfolio-project-]"));
        Assert.Equal(2, page.FindAll(PROJECT_ROWS).Count);
    }

    [Fact]
    public void The_page_watches_the_portfolio_and_each_project_it_shows()
    {
        UseLanguage("en");

        Show();

        Assert.Equal([new LiveItem(LiveItemKind.Portfolio, DefaultServerAnswers.ROADMAP), new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH),
            new LiveItem(LiveItemKind.Project, DefaultServerAnswers.IDEAS)], _feed.Watching);
    }

    [Fact]
    public void A_portfolio_that_cannot_be_read_says_it_does_not_exist()
    {
        UseLanguage("en");
        Server.Refuse<IPortfolioService>(service => service.GetPortfolioAsync(0, default), Refusal.UnknownPortfolio);

        Assert.Equal("This portfolio does not exist.", Show().Find("h1").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Portfolio members", "Delete portfolio", "The projects it lists stay as they are.")]
    [InlineData("ar", "أعضاء المحفظة", "حذف المحفظة", "وتبقى المشاريع التي تدرجها كما هي.")]
    public void Settings_of_a_private_portfolio_list_its_members_and_deleting_leaves_for_the_list(string code, string members, string delete, string intro)
    {
        UseLanguage(code);
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { Visibility = ItemVisibility.Private, Members = [DefaultServerAnswers.SAAD] });
        IRenderedComponent<PortfolioSettingsPage> page = ShowSettings();

        Assert.Equal(members, page.Find("#portfolio-members-section h2").TextContent);
        Assert.Equal(DefaultServerAnswers.SAAD.Name, page.Find("#portfolio-members li bdi").TextContent);
        Assert.Contains(intro, page.Find("#delete-portfolio-dialog").TextContent, StringComparison.Ordinal);
        Assert.Equal(delete, page.Find("#delete-portfolio").TextContent);
        page.Find($"#remove-portfolio-member-{DefaultServerAnswers.SAAD.Id}").Click();
        page.Find("#delete-portfolio-confirm").Click();

        PortfolioMemberForm removed = Assert.Single(Server.Sent<IPortfolioService, PortfolioMemberForm>(service => service.RemoveMemberAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.ROADMAP, (long?)DefaultServerAnswers.SAAD.Id), (removed.PortfolioId, removed.PersonId));
        Assert.Equal([DefaultServerAnswers.ROADMAP], Server.Sent<IPortfolioService, long>(service => service.DeletePortfolioAsync(0, default)));
        Assert.EndsWith(PortfoliosPage.ROUTE, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Only the leads of Art")]
    [InlineData("ar", "يستطيع حذف هذه المحفظة قادة Art")]
    public void Someone_who_may_not_delete_the_portfolio_reads_who_may(string code, string note)
    {
        UseLanguage(code);
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { CanDelete = false });

        IRenderedComponent<PortfolioSettingsPage> page = ShowSettings();

        Assert.Empty(page.FindAll("#delete-portfolio"));
        Assert.StartsWith(note, page.Find("#delete-portfolio-note").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#portfolio-members-section"));
    }

    [Theory]
    [InlineData("en", "Workload", "Report")]
    [InlineData("ar", "عبء العمل", "التقرير")]
    public void A_reader_opens_the_portfolios_Workload_and_its_Report_beside_it_from_its_page(string code, string label, string report)
    {
        UseLanguage(code);
        AnswerPortfolio(DefaultServerAnswers.ROADMAP_DETAIL with { CanEdit = false });

        IRenderedComponent<PortfolioPage> page = Show();

        page.WaitForAssertion(() => Assert.Equal(label, page.Find("#portfolio-workload").TextContent.Trim()));
        Assert.Equal(WorkloadPage.PortfolioPathOf(DefaultServerAnswers.ROADMAP), page.Find("#portfolio-workload").GetAttribute("href"));
        Assert.Equal((report, $"/portfolios/{DefaultServerAnswers.ROADMAP}/report"), (page.Find("#portfolio-workload + #portfolio-report").TextContent.Trim(), page.Find("#portfolio-report").GetAttribute("href")));
    }

    private void AnswerNested()
    {
        NestedPortfolioRow launches = new(9, LAUNCHES, "Launches", ItemVisibility.Public, "Art", new PortfolioRollup(2, 1, 0, new DateOnly(2027, 3, 1)) { ProjectCount = 3 }, []);
        PortfolioDetail top = DefaultServerAnswers.ROADMAP_DETAIL with { Portfolios = [launches] };
        PortfolioDetail inside = DefaultServerAnswers.ROADMAP_DETAIL with
        {
            Id = LAUNCHES,
            Name = "Launches",
            Projects = [DefaultServerAnswers.LAUNCH_ROW with { ProjectId = SPRING, Name = "Spring" }],
        };
        Server.Answer<IPortfolioService, long, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), id => id == LAUNCHES ? inside : top);
    }

    private void LeadArt() =>
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TEAM_LIST with
        {
            Teams = [.. DefaultServerAnswers.TEAM_LIST.Teams.Select(team => team.Id == DefaultServerAnswers.ART ? team with { Rights = new TeamRights(null, TeamRight.Lead) } : team)],
        });

    private void AnswerPortfolio(PortfolioDetail detail) =>
        Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), detail);

    private IReadOnlyList<PortfolioItemsForm> Changed() => Server.Sent<IPortfolioService, PortfolioItemsForm>(service => service.ChangeItemsAsync(default!, default));

    private IRenderedComponent<PortfolioPage> Show() =>
        Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));

    private IRenderedComponent<PortfolioPage> ShowOpenedFromRoadmap()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(PortfolioLink.PathWithTrailOf(LAUNCHES, [DefaultServerAnswers.ROADMAP]));
        return Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, LAUNCHES));
    }

    private IRenderedComponent<PortfolioSettingsPage> ShowSettings() =>
        Render<PortfolioSettingsPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));
}
