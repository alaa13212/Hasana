using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Decisions;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Client.Tests;

public sealed class SearchPageTests : LocalisedContextBase
{
    private static readonly Guid FORM_KEY = new("6f1c2a52-6f0f-4f3b-9f53-3f0f9f1a7d11");

    private static readonly SearchResults FOUND = new(
        new SearchGroup<TaskResult>([new TaskResult(21, "Set up the rig", WorkStatus.ToDo, 1, "Spring release"), new TaskResult(22, "Review shots", WorkStatus.Done, null, null)], 7),
        new SearchGroup<ProjectSummary>([new ProjectSummary(1, "Spring release", ProjectKind.Delivery, ItemVisibility.Public, 3, "Art")], 1),
        new SearchGroup<TeamSummary>([new TeamSummary(3, "Art", null, TeamRights.NONE)], 1),
        new SearchGroup<PersonSummary>([new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example")], 1),
        new SearchGroup<RecordedDecisionResult>(
        [
            new RecordedDecisionResult(new RecordedDecisionSummary(41, 1, "Ship the rig in May", new DateOnly(2026, 12, 7), []), "Spring release"),
            new RecordedDecisionResult(new RecordedDecisionSummary(42, 1, "Rent a rig", new DateOnly(2026, 12, 1), [], WithdrawnAt: new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)), "Spring release"),
        ], 2),
        new SearchGroup<GoalSummary>(
        [
            new GoalSummary(51, "Rig twice as fast", 3, "Art", null, new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1), false, ItemVisibility.Private) { Status = GoalStatus.AtRisk },
            new GoalSummary(52, "Own a rig", null, null, null, new GoalYear(new DateOnly(2026, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1), false, ItemVisibility.Public) { Status = GoalStatus.Missed, IsClosed = true },
        ], 6),
        new SearchGroup<FormResult>([new FormResult(61, "Rig request", "Art", FORM_KEY)], 1),
        null,
        null);

    public SearchPageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), FOUND);
    }

    [Theory]
    [InlineData("en", StatusGap.SinceReopening, "No status since reopening", "Status late")]
    [InlineData("ar", StatusGap.SinceReopening, "لا حالة منذ إعادة الفتح", "تحديث الحالة متأخر")]
    [InlineData("en", StatusGap.NotCurrent, "No current status", "Status late")]
    [InlineData("ar", StatusGap.NotCurrent, "لا حالة حاليًا", "تحديث الحالة متأخر")]
    public void A_found_project_tells_why_it_has_no_status_and_that_an_update_is_late(string code, StatusGap gap, string none, string late)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectStanding> standing = Render<ProjectStanding>(parameters => parameters.Add(shown => shown.Status, new ProjectStatusReadout(null, Gap: gap, IsLate: true)).Add(shown => shown.IsQuietBeforeFirst, true));

        Assert.Equal((none, late), (standing.Find(".text-muted").TextContent, standing.Find(".status-late").TextContent));
    }

    [Theory]
    [InlineData("en", "Search", "Search tasks, projects, teams, people, Recorded decisions, goals and open forms.")]
    [InlineData("ar", "البحث", "ابحث عن المهام والمشاريع والفرق والأشخاص والقرارات المسجَّلة والأهداف والنماذج المفتوحة.")]
    public void Without_words_the_page_says_what_can_be_searched_for_and_asks_the_server_nothing(string code, string title, string hint)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Show(SearchPage.ROUTE);

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(hint, page.Find("#search-hint").TextContent);
        Assert.Empty(page.FindAll("#search-empty"));
        Assert.Empty(Server.CallsTo<ISearchService>(service => service.SearchAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Tasks", "Projects", "Teams", "People", "Recorded decisions", "Goals", "Forms", "See all")]
    [InlineData("ar", "المهام", "المشاريع", "الفرق", "الأشخاص", "القرارات المسجَّلة", "الأهداف", "النماذج", "عرض الكل")]
    public void Results_are_grouped_by_kind_with_their_whole_count_and_a_way_to_see_all_of_a_kind(string code, string tasks, string projects, string teams, string people, string decisions,
        string goals, string forms, string seeAll)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));

        Assert.Equal([tasks, projects, teams, people, decisions, goals, forms], page.FindAll("section h2").Select(heading => heading.TextContent));
        Assert.Equal(["7", "1", "1", "1", "2", "6", "1"], page.FindAll("section > .section-head .section-count").Select(count => count.TextContent));
        Assert.Equal(seeAll, page.Find("#search-task-all").TextContent);
        Assert.EndsWith("/search?q=rig&kind=task", page.Find("#search-task-all").GetAttribute("href"));
        Assert.Empty(page.FindAll("#search-project-all"));
        Assert.Equal(["Set up the rig", "Review shots"], page.FindAll("#search-task-items a").Select(link => link.TextContent));
        Assert.Equal("Spring release", page.Find("#search-task-21 .item-cell .truncate").TextContent);
        Assert.Equal("Mona Al-Saud", page.Find("#search-person-8 .font-medium").TextContent);
        Assert.Equal("mona@alnoor.example", page.Find("#search-person-8 .item-cell .truncate").TextContent);
        Assert.Empty(page.FindAll("#search-person-8 a"));
        Assert.Equal("Art", page.Find("#search-project-1 .project-owner bdi[dir=auto]").TextContent);
        Assert.Equal(ProjectLink.PathOf(1), page.Find("#search-project-1 a").GetAttribute("href"));
        Assert.Equal(TeamLink.PathOf(3), page.Find("#search-team-3 a").GetAttribute("href"));
        Assert.Empty(page.FindAll("#search-empty"));
        Assert.Equal("rig", Assert.Single(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default))).Text);
    }

    [Theory]
    [InlineData("en", "Organisation goal", "At risk", "Q1 2027")]
    [InlineData("ar", "هدف المنظمة", "معرّض للخطر", "الربع الأول 2027")]
    public void A_goal_shows_its_team_period_and_status_dimmed_once_closed_and_a_form_its_team_and_each_opens_its_page(string code, string organisation, string atRisk, string period)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));

        Assert.EndsWith("/search?q=rig&kind=goal", page.Find("#search-goal-all").GetAttribute("href"));
        Assert.Equal(GoalLink.PathOf(51), page.Find("#search-goal-51 a").GetAttribute("href"));
        Assert.Equal(atRisk, page.Find("#search-goal-51 .status-badge").TextContent);
        Assert.Equal(["Art", organisation], page.FindAll("#search-goal-items .goal-team").Select(cell => cell.TextContent.Trim()));
        Assert.Equal(period, page.Find("#search-goal-51 .goal-period").TextContent);
        Assert.DoesNotContain("goal-closed", page.Find("#search-goal-51").ClassList);
        Assert.Contains("goal-closed", page.Find("#search-goal-52").ClassList);
        Assert.Equal(FormLink.PathOf(FORM_KEY), page.Find("#search-form-61 a").GetAttribute("href"));
        Assert.Equal("Art", page.Find("#search-form-61 .item-cell bdi[dir=auto]").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Withdrawn")]
    [InlineData("ar", "مسحوب")]
    public void A_recorded_decision_shows_its_project_and_date_a_withdrawn_one_is_struck_and_marked_and_opening_one_reads_it(string code, string withdrawn)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));

        Assert.Equal(["Ship the rig in May", "Rent a rig"], page.FindAll("#search-recordeddecision-items button").Select(link => link.TextContent.Trim()));
        Assert.Equal("Spring release", page.Find("#search-recorded-decision-41 .text-sm bdi[dir=auto]").TextContent);
        Assert.Contains("font-medium", page.Find("#search-recorded-decision-open-41").ClassList);
        Assert.Empty(page.FindAll("#search-recorded-decision-open-41-withdrawn"));
        Assert.Contains("line-through", page.Find("#search-recorded-decision-open-42").ClassList);
        Assert.Equal(withdrawn, page.Find("#search-recorded-decision-open-42-withdrawn").TextContent);

        RecordedDecisionSummary rent = FOUND.RecordedDecisions.Items[1].Decision;
        Server.Answer<IRecordedDecisionService, RecordedDecisionView>(service => service.GetAsync(0, default),
            new RecordedDecisionView(rent, "Spring release", false, string.Empty, "<p>Cheaper</p>", [], [], new RecordedDecisionHistory([], false), [], 0));

        page.Find("#search-recorded-decision-open-42").Click();

        page.WaitForAssertion(() => Assert.Equal("Rent a rig", page.Find("#search-recorded-decision-details-what").TextContent));
        Assert.Equal(42, Assert.Single(Server.Sent<IRecordedDecisionService, long>(service => service.GetAsync(0, default))));
    }

    [Theory]
    [InlineData("en", "Superseded by")]
    [InlineData("ar", "حلّ محلّه")]
    public void A_superseded_recorded_decision_is_muted_and_names_the_decision_that_supersedes_it_which_opens_from_there(string code, string supersededBy)
    {
        UseLanguage(code);
        RecordedDecisionSummary newer = new(43, 1, "Ship the rig in June", new DateOnly(2026, 12, 9), []);
        RecordedDecisionSummary older = new(41, 1, "Ship the rig in May", new DateOnly(2026, 12, 7), [], SupersededBy: new SupersedingDecisionView(43, "Ship the rig in June"));
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), FOUND with
        {
            RecordedDecisions = new SearchGroup<RecordedDecisionResult>([new RecordedDecisionResult(newer, "Spring release"), new RecordedDecisionResult(older, "Spring release")], 2),
        });
        Server.Answer<IRecordedDecisionService, RecordedDecisionView>(service => service.GetAsync(0, default),
            new RecordedDecisionView(newer, "Spring release", false, string.Empty, string.Empty, [], [], new RecordedDecisionHistory([], false), [], 0));

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));

        Assert.Empty(page.FindAll("#search-recorded-decision-open-43-superseded"));
        Assert.Contains("text-muted", page.Find("#search-recorded-decision-open-41").ClassList);
        Assert.DoesNotContain("line-through", page.Find("#search-recorded-decision-open-41").ClassList);
        Assert.Equal($"{supersededBy} Ship the rig in June", Flat(page.Find("#search-recorded-decision-open-41-superseded").TextContent));
        AssertFitsAPhone(page);

        page.Find("#search-recorded-decision-open-41-superseded-open").Click();

        page.WaitForAssertion(() => Assert.Equal("Ship the rig in June", page.Find("#search-recorded-decision-details-what").TextContent));
        Assert.Equal(43, Assert.Single(Server.Sent<IRecordedDecisionService, long>(service => service.GetAsync(0, default))));
    }

    [Fact]
    public void A_completed_task_is_dimmed_and_a_task_shows_its_project_and_status_under_its_name()
    {
        UseLanguage("en");

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));

        Assert.Contains("task-done", page.Find("#search-task-22").ClassList);
        Assert.DoesNotContain("task-done", page.Find("#search-task-21").ClassList);
        Assert.Equal(["Set up the rig", "Spring release", "To do"], page.Find("#search-task-21").QuerySelectorAll("a, .item-cell .truncate, .badge").Select(part => part.TextContent));
    }

    [Fact]
    public async Task Checking_a_task_off_shows_it_done_at_once_and_open_again_when_the_server_refuses()
    {
        UseLanguage("en");
        TaskResult found = new(21, "Set up the rig", WorkStatus.ToDo, 1, "Spring release") { Row = new TaskRow(21, "Set up the rig", WorkStatus.ToDo, 0), CanChange = true };
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty with { Tasks = new SearchGroup<TaskResult>([found], 1) });
        TaskCompletionSource<object?> pending = Server.Hold<ITaskService>(service => service.SetStatusAsync(default!, default));
        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));

        Task clicked = page.Find("#search-check-21").ClickAsync(new MouseEventArgs());

        Assert.Equal(("Done", "Done"), (page.Find("#search-check-21").GetAttribute("data-status"), page.Find("#search-task-21 .badge").TextContent));
        Assert.Contains("task-done", page.Find("#search-task-21").ClassList);
        pending.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));
        await clicked;
        Assert.Equal(("ToDo", "To do"), (page.Find("#search-check-21").GetAttribute("data-status"), page.Find("#search-task-21 .badge").TextContent));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_found_task_is_assigned_and_dated_in_its_row_by_whoever_may(string code)
    {
        UseLanguage(code);
        TaskResult[] found = [FoundRow(21), FoundRow(22)];
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty with { Tasks = new SearchGroup<TaskResult>(found, 2) });
        Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default), [new TaskRowRights(21, true, new TaskDateRights(21, true, true, "Design"))]);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#search-task-21 [id^=assignee-of-21]")));
        Assert.NotEmpty(page.FindAll("#search-task-21 [id^=due-of-21]"));
        Assert.Empty(page.FindAll("#search-task-22 [id^=assignee-of-22], #search-task-22 [id^=due-of-22]"));
        AssertFitsAPhone(page);

        static TaskResult FoundRow(long id) => new(id, "Set up the rig", WorkStatus.ToDo, 1, "Spring release") { Row = new TaskRow(id, "Set up the rig", WorkStatus.ToDo, 0), CanChange = true };
    }

    [Theory]
    [InlineData("en", "Showing the first 2 of 7.", "All results")]
    [InlineData("ar", "يظهر أول 2 من 7.", "كل النتائج")]
    public void Showing_one_kind_lists_its_results_with_a_way_back_and_says_when_only_the_first_are_shown(string code, string showingFirst, string allResults)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig", Kind: SearchKind.Task)));

        Assert.Equal(SearchKind.Task, Assert.Single(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default))).Kind);
        Assert.Empty(page.FindAll("#search-task-all"));
        Assert.Equal(showingFirst, page.Find("section#search-task > p.text-muted").TextContent);
        Assert.Equal(allResults, page.Find("#search-all-results").TextContent);
        Assert.EndsWith("/search?q=rig", page.Find("#search-all-results").GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "Search for at most 200 characters.")]
    [InlineData("ar", "ابحث بما لا يزيد على 200 حرف.")]
    public void A_refused_search_says_why_and_does_not_keep_loading(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<ISearchService>(service => service.SearchAsync(default!, default), Refusal.SearchTooLong);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery(new string('a', SearchForm.MAX_TEXT_LENGTH + 1))));

        Assert.Equal(message, page.Find("[role=alert]").TextContent);
        Assert.DoesNotContain(code == "en" ? "Loading" : "جار", page.Markup);
        Assert.Empty(page.FindAll("section"));
    }

    [Fact]
    public void An_earlier_search_that_ends_while_a_newer_one_runs_does_not_say_nothing_matches()
    {
        UseLanguage("en");
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));
        TaskCompletionSource<SearchResults> first = Server.HoldNext<ISearchService, SearchResults>(service => service.SearchAsync(default!, default));
        TaskCompletionSource<SearchResults> second = Server.HoldNext<ISearchService, SearchResults>(service => service.SearchAsync(default!, default));
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rigs")));
        navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rigsx")));
        first.SetResult(SearchResults.Empty);

        Assert.Empty(page.FindAll("#search-empty"));
        second.SetResult(SearchResults.Empty);
        page.WaitForAssertion(() => Assert.Equal("Nothing matches “rigsx”.", page.Find("#search-empty").TextContent));
    }

    [Fact]
    public void The_results_stay_until_the_next_ones_arrive()
    {
        UseLanguage("en");
        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("rig")));
        TaskCompletionSource<SearchResults> next = Server.HoldNext<ISearchService, SearchResults>(service => service.SearchAsync(default!, default));

        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchAddress.Write(new SearchQuery("rigs")));

        Assert.Equal("Set up the rig", page.Find("#search-task-21 a").TextContent);
        Assert.DoesNotContain("Loading", page.Markup);
        next.SetResult(SearchResults.Empty);
        page.WaitForAssertion(() => Assert.Equal("Nothing matches “rigs”.", page.Find("#search-empty").TextContent));
    }

    [Fact]
    public void Empty_results_do_not_say_nothing_matches_the_next_words_while_they_load()
    {
        UseLanguage("en");
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("zzz")));
        TaskCompletionSource<SearchResults> next = Server.HoldNext<ISearchService, SearchResults>(service => service.SearchAsync(default!, default));

        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchAddress.Write(new SearchQuery("rig")));

        Assert.Empty(page.FindAll("#search-empty"));
        next.SetResult(FOUND);
        page.WaitForAssertion(() => Assert.Equal("Set up the rig", page.Find("#search-task-21 a").TextContent));
    }

    [Fact]
    public void Typing_while_one_kind_is_shown_goes_on_searching_that_kind()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        Show(SearchAddress.Write(new SearchQuery("rig", Kind: SearchKind.Task)));
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("rigs");
        clock.Advance(TimeSpan.FromSeconds(1));

        box.WaitForAssertion(() => Assert.EndsWith("/search?q=rigs&kind=task", Services.GetRequiredService<NavigationManager>().Uri));
    }

    [Theory]
    [InlineData("en", "Nothing matches “zzz”.")]
    [InlineData("ar", "لا شيء يطابق «zzz».")]
    public void Nothing_found_is_said_only_when_nothing_of_any_kind_was_found(string code, string message)
    {
        UseLanguage(code);
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("zzz")));

        Assert.Equal(message, page.Find("#search-empty").TextContent);
        Assert.Empty(page.FindAll("section"));
    }

    [Fact]
    public void Opening_a_task_shows_it_beside_the_results_and_closing_it_keeps_the_search()
    {
        UseLanguage("en");

        IRenderedComponent<SearchPage> page = Show($"{SearchAddress.Write(new SearchQuery("rig"))}&task=21");

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal("true", page.Find("#search-task-21 a").GetAttribute("aria-current"));
        Assert.EndsWith("/search?q=rig&task=21", page.Find("#search-task-21 a").GetAttribute("href"));
        page.Find("#close-task").Click();
        Assert.Empty(page.FindAll("#task-pane"));
        Assert.EndsWith("/search?q=rig", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [InlineData("en", "Search")]
    [InlineData("ar", "ابحث")]
    public void The_search_box_is_labelled_in_the_language_of_the_screen(string code, string placeholder)
    {
        UseLanguage(code);

        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        Assert.Equal(placeholder, box.Find("#search-box").GetAttribute("placeholder"));
        Assert.Equal("search", box.Find("form").GetAttribute("role"));
        Assert.Equal("auto", box.Find("#search-box").GetAttribute("dir"));
    }

    [Fact]
    public void Typing_in_the_search_box_of_the_search_page_searches_once_typing_pauses_and_goes_on_in_place()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo(SearchPage.ROUTE);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("ri");
        clock.Advance(TimeSpan.FromMilliseconds(100));
        box.Find("#search-box").Input("rig & ٣");
        clock.Advance(TimeSpan.FromMilliseconds(250));

        Assert.EndsWith("/search", navigation.Uri);
        clock.Advance(TimeSpan.FromMilliseconds(100));
        box.WaitForAssertion(() => Assert.EndsWith("/search?q=rig%20%26%20%D9%A3", navigation.Uri));
        const string longer = "rig & ٣ x";
        box.Find("#search-box").Input(longer);
        box.WaitForAssertion(() => Assert.Equal(longer, box.Find("#search-box").GetAttribute("value")));
        clock.Advance(TimeSpan.FromSeconds(1));
        box.WaitForAssertion(() => Assert.EndsWith("%20x", navigation.Uri));
        Assert.True(navigation.History.First().Options.ReplaceHistoryEntry);
        Assert.Equal(longer, box.Find("#search-box").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "All results for “rig”", "Projects", "Tasks", "Goals", "Teams", "Forms")]
    [InlineData("ar", "كل النتائج عن «rig»", "المشاريع", "المهام", "الأهداف", "الفرق", "النماذج")]
    public void Words_typed_on_another_page_list_what_they_find_to_open_at_once(string code, string all, params string[] kinds)
    {
        UseLanguage(code);
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();
        TypeRig(box, clock);

        box.WaitForAssertion(() => Assert.Equal(all, box.Find("#search-see-all").TextContent.Trim().Replace("\u2068", string.Empty).Replace("\u2069", string.Empty)));
        Assert.Equal(kinds, box.FindAll("#search-finds .search-find-kind").Select(kind => kind.TextContent));
        Assert.Equal(["/projects/1", "/projects/1?task=21", "/search?q=rig&task=22", "/goals/51", "/goals/52", "/teams/3", $"/forms/{FORM_KEY}"],
            box.FindAll("#search-finds a").Select(link => link.GetAttribute("href")));
        AssertFitsAPhone(box);
    }

    [Fact]
    public async Task The_arrow_keys_pick_what_enter_opens_and_with_nothing_picked_it_shows_all_the_results()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        IRenderedComponent<SearchBox> box = Render<SearchBox>();
        TypeRig(box, clock);
        box.WaitForElement("#search-find-1");

        box.Find("div.relative").KeyDown("ArrowDown");
        box.Find("div.relative").KeyDown("ArrowDown");
        Assert.Equal("true", box.Find("#search-find-1").GetAttribute("aria-current"));
        box.Find("form").Submit();
        Assert.EndsWith("/projects/1?task=21", navigation.Uri);
        Assert.Empty(box.FindAll("#search-finds"));

        TypeRig(box, clock);
        await box.WaitForElement("#search-see-all").ClickAsync();
        Assert.EndsWith("/search?q=rig&scope=project%3A1", navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Comment", "Nothing here matches “rig”. Found elsewhere:")]
    [InlineData("ar", "تعليق", "لا شيء هنا يطابق «rig». وُجد في أماكن أخرى:")]
    public void A_task_found_by_another_text_than_its_name_says_which_and_near_ones_are_called_so(string code, string place, string near)
    {
        UseLanguage(code);
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        TaskResult commented = new(21, "Returns", WorkStatus.ToDo, 1, "Spring release") { Excerpt = new SearchExcerpt(SearchPlace.Comment, "The ", "rig", " is late") };
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.NearestOf(NearMatch.Elsewhere, new SearchGroup<TaskResult>([commented], 1)));

        IRenderedComponent<SearchBox> box = Render<SearchBox>();
        TypeRig(box, clock);
        box.WaitForAssertion(() => Assert.Equal(near, WithoutIsolation(box.Find("#search-finds-near").TextContent)));
        Assert.Equal($"{place}The rig is late", box.Find("#search-find-0 .found-excerpt").TextContent);
        Assert.Equal("rig", box.Find("#search-find-0 mark").TextContent);
        Assert.True(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)).Last().ShouldGuide);

        IRenderedComponent<SearchPage> page = Show($"{SearchPage.ROUTE}?q=rig&scope=project%3A2");
        page.WaitForAssertion(() => Assert.StartsWith(near, WithoutIsolation(page.Find("#search-near").TextContent)));
        Assert.Equal("/search?q=rig", page.Find("#search-everywhere").GetAttribute("href"));
        Assert.Equal($"{place}The rig is late", page.Find("#search-task-21 .found-excerpt").TextContent);
        Assert.Empty(page.FindAll("#search-empty"));
    }

    [Theory]
    [InlineData("?q=rig&scope=project%3A2", "Nothing matches “rig”.")]
    [InlineData("?scope=project%3A2", "No tasks match this filter.")]
    public void A_search_within_a_place_that_finds_nothing_names_the_words_it_looked_for(string address, string expected)
    {
        UseLanguage("en");
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);

        IRenderedComponent<SearchPage> page = Show(SearchPage.ROUTE + address);

        page.WaitForAssertion(() => Assert.Equal(expected, WithoutIsolation(page.Find("#search-empty").TextContent)));
    }

    [Fact]
    public void Words_that_find_nothing_at_all_say_so_under_the_box()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();
        TypeRig(box, clock);

        box.WaitForAssertion(() => Assert.Equal("Nothing found. Try fewer words.", box.Find("#search-finds-none").TextContent));
    }

    [Fact]
    public void Escape_and_emptying_the_box_close_what_was_found()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();
        TypeRig(box, clock);
        box.WaitForElement("#search-finds");
        box.Find("div.relative").KeyDown("Escape");
        Assert.Empty(box.FindAll("#search-finds"));

        TypeRig(box, clock);
        box.WaitForElement("#search-finds");
        box.Find("#search-box").Input(string.Empty);
        Assert.Empty(box.FindAll("#search-finds"));
    }

    [Fact]
    public void Pressing_enter_in_the_search_box_searches_at_once()
    {
        UseLanguage("en");
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("rig");
        box.Find("form").Submit();

        Assert.EndsWith("/search?q=rig", Services.GetRequiredService<BunitNavigationManager>().Uri);
    }

    [Fact]
    public void The_search_box_shows_the_words_of_the_address_and_empties_when_another_page_opens()
    {
        UseLanguage("en");
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo(SearchAddress.Write(new SearchQuery("hero banner")));

        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        Assert.Equal("hero banner", box.Find("#search-box").GetAttribute("value"));
        navigation.NavigateTo(ProjectLink.PathOf(1));
        Assert.Equal(string.Empty, box.Find("#search-box").GetAttribute("value") ?? string.Empty);
    }

    [Theory]
    [InlineData("en", "Late")]
    [InlineData("ar", "متأخر")]
    public void A_late_project_is_marked_late_among_the_results(string code, string late)
    {
        UseLanguage(code);
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default),
            FOUND with { Projects = new SearchGroup<ProjectSummary>([FOUND.Projects.Items[0] with { IsLate = true, TargetFinish = new DateOnly(2026, 1, 5) }], 1) });

        IRenderedComponent<SearchPage> page = Show(SearchAddress.Write(new SearchQuery("spring")));

        Assert.Equal(late, page.Find("#search-project-1 .project-late").TextContent);
        AssertFitsAPhone(page);
    }

    private IRenderedComponent<SearchPage> Show(string path)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return Render<SearchPage>();
    }

    private static string WithoutIsolation(string text) => text.Trim().Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private static void TypeRig(IRenderedComponent<SearchBox> box, FakeTimeProvider clock)
    {
        box.Find("#search-box").Input("rig");
        clock.Advance(TimeSpan.FromSeconds(1));
    }
}
