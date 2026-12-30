using System.Globalization;
using Bunit;
using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

/// <summary>Screens in a browser in Honolulu, where it is still the day before the organisation's in Riyadh.</summary>
public sealed class OrganisationCalendarScreenTests : LocalisedContextBase
{
    private const string TASK_DUE_ID = "#task-due-date";

    /// <summary>9 December 01:30 in Riyadh and 8 December 12:30 in Honolulu.</summary>
    private static readonly DateTimeOffset NOW = new(2026, 12, 8, 22, 30, 0, TimeSpan.Zero);

    /// <summary>From <see cref="NOW" /> to 10 December in Riyadh.</summary>
    private static readonly TimeSpan TO_MIDNIGHT = TimeSpan.FromMinutes(22 * 60 + 30);

    /// <summary>The shortest and the longest time from midnight until an open page reads again.</summary>
    private static readonly TimeSpan SOONEST_READ = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan LATEST_READ = TimeSpan.FromSeconds(60);

    private static readonly DateOnly TODAY = new(2026, 12, 9);
    private static readonly CalendarSettings RIYADH = new([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], "Asia/Riyadh");
    private static readonly PersonSummary SARA = new(9, "Sara Nasser", "sara@alnoor.example");
    private static readonly SignedInPerson HUDA = new(1, "Huda", false, HasLetterShortcuts: true);

    private readonly FakeTimeProvider _clock = new(NOW);

    private int CalendarReads => Server.CallsTo<IWorkingCalendarService>(service => service.GetCalendarSettingsAsync(default)).Count;

    public OrganisationCalendarScreenTests()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Pacific/Honolulu"));
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { DueDate = TODAY, CanEditDueDate = true });
    }

    [Theory]
    [InlineData("en", "Today", "Yesterday")]
    [InlineData("ar", "اليوم", "أمس")]
    public void The_Decisions_tab_writes_days_as_read_on_the_organisations_today(string code, string today, string yesterday)
    {
        UseLanguage(code);
        AnswerDecisions();

        IRenderedComponent<ProjectPage> page = ShowProject($"?{ProjectLink.VIEW_QUERY}={ProjectLink.DECISIONS_VIEW}");

        Assert.Equal([today, yesterday], page.FindAll(".decision-table .item-cell.whitespace-nowrap").Select(cell => cell.TextContent));
    }

    [Theory]
    [InlineData("en", "Today", "Yesterday")]
    [InlineData("ar", "اليوم", "أمس")]
    public void The_Inbox_groups_its_items_under_the_organisations_days_and_keeps_times_in_the_browsers_zone(string code, string today, string yesterday)
    {
        UseLanguage(code);
        AnswerInbox();

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal([today, yesterday], page.FindAll("#inbox-items .list-heading").Select(heading => heading.TextContent));
        Assert.Contains("11:30", page.Find("#inbox-item-1 .inbox-time time").GetAttribute("title"));
        Assert.Contains("10:30", page.Find("#inbox-item-2 .inbox-time time").GetAttribute("title"));
    }

    [Theory]
    [InlineData("en", "Good afternoon", "Wednesday, 9 December")]
    [InlineData("ar", "مساء الخير", "الأربعاء، 9 ديسمبر")]
    public void Homes_greeting_follows_the_device_and_its_date_the_organisation(string code, string greeting, string date)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = RenderSignedIn<Home>(HUDA);

        Assert.Contains(greeting, home.Find("h1").TextContent);
        Assert.Equal(date, home.Find("#home-date").TextContent);
    }

    [Fact]
    public void Home_shows_no_date_until_the_calendar_has_arrived()
    {
        UseLanguage("en");
        TaskCompletionSource<CalendarSettings> settings = Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));

        IRenderedComponent<Home> home = RenderSignedIn<Home>(HUDA);
        Assert.True(string.IsNullOrWhiteSpace(home.Find("#home-date").TextContent));
        settings.SetResult(RIYADH);

        home.WaitForAssertion(() => Assert.Equal("Wednesday, 9 December", home.Find("#home-date").TextContent));
    }

    [Fact]
    public void Opening_a_project_with_a_task_and_a_filter_beside_its_dates_reads_the_settings_once()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowProject($"?{ProjectLink.TASK_QUERY}={DefaultServerAnswers.SETUP_TASK}");
        page.Find("#project-dates-toggle").Click();
        page.Find("#show-tasks-button").Click();

        Assert.Contains("Today", page.Find(TASK_DUE_ID).TextContent);
        Assert.NotEmpty(page.FindAll("#project-start-date"));
        Assert.Equal(1, CalendarReads);
    }

    [Fact]
    public void The_settings_are_read_again_as_another_page_opens_and_not_for_another_view_of_the_same()
    {
        UseLanguage("en");
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        ShowProject(string.Empty);

        navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?{ProjectLink.VIEW_QUERY}={ProjectLink.DECISIONS_VIEW}");
        Assert.Equal(1, CalendarReads);

        navigation.NavigateTo(InboxPage.ROUTE);
        Render<InboxPage>();
        Assert.Equal(2, CalendarReads);
    }

    [Fact]
    public void A_changed_time_zone_shows_once_the_next_page_opens()
    {
        UseLanguage("en");
        AnswerDecisions();
        ShowProject(string.Empty);
        AnswerSettings(RIYADH with { TimeZone = "Pacific/Honolulu" });

        IRenderedComponent<ProjectPage> page = ShowProject($"?{ProjectLink.VIEW_QUERY}={ProjectLink.DECISIONS_VIEW}");
        Assert.Equal(["Today", "Yesterday"], page.FindAll(".decision-table .item-cell.whitespace-nowrap").Select(cell => cell.TextContent));

        AnswerInbox();
        Services.GetRequiredService<NavigationManager>().NavigateTo(InboxPage.ROUTE);
        IRenderedComponent<InboxPage> inbox = Render<InboxPage>();
        Assert.Equal("Today", Assert.Single(inbox.FindAll("#inbox-items .list-heading")).TextContent);
    }

    [Fact]
    public void A_task_shows_its_dates_only_once_the_calendar_has_arrived()
    {
        UseLanguage("en");
        TaskCompletionSource<CalendarSettings> settings = Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK));
        Assert.Empty(pane.FindAll(TASK_DUE_ID));
        settings.SetResult(RIYADH);

        pane.WaitForAssertion(() => Assert.Contains("Today", pane.Find(TASK_DUE_ID).TextContent));
    }

    [Fact]
    public void A_project_shows_its_dates_only_once_the_calendar_has_arrived()
    {
        UseLanguage("en");
        AnswerDecisions();
        TaskCompletionSource<CalendarSettings> settings = Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));

        IRenderedComponent<ProjectPage> page = ShowProject($"?{ProjectLink.VIEW_QUERY}={ProjectLink.DECISIONS_VIEW}");
        Assert.Empty(page.FindAll(".decision-table"));
        settings.SetResult(RIYADH);

        page.WaitForAssertion(() => Assert.Equal(["Today", "Yesterday"], page.FindAll(".decision-table .item-cell.whitespace-nowrap").Select(cell => cell.TextContent)));
    }

    [Fact]
    public void A_search_and_a_team_list_projects_only_once_the_calendar_has_arrived()
    {
        UseLanguage("en");
        ProjectSummary project = new(1, "Spring release", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.CHARACTERS, "Characters") { TargetFinish = TODAY };
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty with { Projects = new SearchGroup<ProjectSummary>([project], 1) });
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), [project]);
        TaskCompletionSource<CalendarSettings> settings = Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchAddress.Write(new SearchQuery("spring")));

        IRenderedComponent<SearchPage> search = Render<SearchPage>();
        IRenderedComponent<TeamPage> team = Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, DefaultServerAnswers.CHARACTERS));
        Assert.Empty(search.FindComponents<ProjectWhen>());
        Assert.Empty(team.FindComponents<ProjectWhen>());
        settings.SetResult(RIYADH);

        search.WaitForAssertion(() => Assert.Contains("Today", search.FindComponent<ProjectWhen>().Markup));
        team.WaitForAssertion(() => Assert.Contains("Today", team.FindComponent<ProjectWhen>().Markup));
    }

    [Fact]
    public void A_project_opens_with_whole_dates_when_the_settings_cannot_be_read()
    {
        UseLanguage("en");
        AnswerDecisions();
        Server.Fault<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default), new HttpRequestException("The server is away."));

        IRenderedComponent<ProjectPage> page = ShowProject($"?{ProjectLink.VIEW_QUERY}={ProjectLink.DECISIONS_VIEW}");

        Assert.Equal([TODAY, TODAY.AddDays(-1)], page.FindAll(".decision-table .item-cell.whitespace-nowrap").Select(cell => DateOnly.Parse(cell.TextContent, CultureInfo.CurrentCulture)));
    }

    [Fact]
    public void Dates_stay_whole_when_the_settings_cannot_be_read_and_are_named_on_the_next_page()
    {
        UseLanguage("en");
        Server.Fault<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default), new HttpRequestException("The server is away."));
        IRenderedComponent<DueWhen> due = Render<DueWhen>(parameters => parameters.Add(shown => shown.Day, TODAY));
        Assert.Contains(TODAY.ToString("d", CultureInfo.CurrentCulture), due.Markup);

        AnswerSettings(RIYADH);
        Services.GetRequiredService<NavigationManager>().NavigateTo(InboxPage.ROUTE);

        Assert.Contains("today", due.Find(".due-when").TextContent);
    }

    [Fact]
    public void An_answer_for_the_page_before_does_not_replace_the_open_pages()
    {
        UseLanguage("en");
        TaskCompletionSource<CalendarSettings> late = Server.HoldNext<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));
        IRenderedComponent<DueWhen> due = Render<DueWhen>(parameters => parameters.Add(shown => shown.Day, TODAY));
        Services.GetRequiredService<NavigationManager>().NavigateTo(InboxPage.ROUTE);
        Assert.Contains("today", due.Find(".due-when").TextContent);

        late.SetResult(RIYADH with { TimeZone = "Pacific/Honolulu" });
        _clock.Advance(TimeSpan.FromSeconds(1));
        due.Render();

        Assert.Contains("today", due.Find(".due-when").TextContent);
    }

    [Theory]
    [InlineData("en", "Today", "Yesterday")]
    [InlineData("ar", "اليوم", "أمس")]
    public void Midnight_in_the_organisation_draws_the_day_words_of_an_open_page_anew(string code, string today, string yesterday)
    {
        UseLanguage(code);
        AnswerDecisions();
        IRenderedComponent<ProjectPage> page = ShowProject($"?{ProjectLink.VIEW_QUERY}={ProjectLink.DECISIONS_VIEW}");
        Assert.Equal([today, yesterday], DecisionDays(page));

        _clock.Advance(TO_MIDNIGHT - TimeSpan.FromSeconds(1));
        Assert.Equal([today, yesterday], DecisionDays(page));
        _clock.Advance(TimeSpan.FromSeconds(1));
        page.WaitForAssertion(() => Assert.Equal(yesterday, DecisionDays(page)[0]));

        _clock.Advance(TimeSpan.FromDays(1));
        page.WaitForAssertion(() => Assert.DoesNotContain(yesterday, DecisionDays(page)));
    }

    [Fact]
    public void A_while_after_midnight_the_lists_whose_lateness_the_server_tells_are_read_again()
    {
        UseLanguage("en");
        IRenderedComponent<PortfoliosPage> list = Render<PortfoliosPage>();
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK));
        IRenderedComponent<Home> home = RenderSignedIn<Home>(HUDA);
        Render<DueWhen>(parameters => parameters.Add(shown => shown.Day, TODAY));
        Server.ClearCalls();

        _clock.Advance(TO_MIDNIGHT + SOONEST_READ - TimeSpan.FromSeconds(1));
        Assert.Empty(Server.CallsTo<IPortfolioService>(service => service.GetPortfoliosAsync(default)));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)));
        Assert.Empty(Server.CallsTo<IWidgetNumbersService>(service => service.GetMineAsync(default)));

        _clock.Advance(LATEST_READ);

        list.WaitForAssertion(() => Assert.Single(Server.CallsTo<IPortfolioService>(service => service.GetPortfoliosAsync(default))));
        pane.WaitForAssertion(() => Assert.NotEmpty(Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default))));
        home.WaitForAssertion(() => Assert.Single(Server.CallsTo<IWidgetNumbersService>(service => service.GetMineAsync(default))));
    }

    [Fact]
    public void Open_pages_read_again_at_a_moment_of_their_own_after_each_midnight()
    {
        const int midnights = 8;
        UseLanguage("en");
        WaitsClock clock = new(NOW);
        Services.AddSingleton<TimeProvider>(clock);
        Render<DueWhen>(parameters => parameters.Add(shown => shown.Day, TODAY));
        int before = Waits().Count;

        for (int midnight = 0; midnight < midnights; midnight++)
            clock.Advance(TimeSpan.FromDays(1));

        TimeSpan[] waits = Waits().Skip(before).ToArray();
        Assert.Equal(midnights, waits.Length);
        Assert.True(waits.Distinct().Count() > 1);
        return;

        IReadOnlyList<TimeSpan> Waits() => clock.WaitsWithin(SOONEST_READ, LATEST_READ);
    }

    [Fact]
    public async Task A_tab_that_slept_over_midnight_shows_the_new_day_once_it_is_seen_again()
    {
        UseLanguage("en");
        SleepingClock clock = new(NOW);
        StubBrowserDocument document = new();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton<IBrowserDocument>(document);
        IRenderedComponent<DueWhen> due = Render<DueWhen>(parameters => parameters.Add(shown => shown.Day, TODAY));
        IRenderedComponent<PortfoliosPage> list = Render<PortfoliosPage>();
        Assert.Contains("today", due.Find(".due-when").TextContent);
        Server.ClearCalls();

        await document.ShowAgainAsync();
        Assert.Empty(Server.CallsTo<IPortfolioService>(service => service.GetPortfoliosAsync(default)));

        clock.Now += TimeSpan.FromHours(30);
        await document.ShowAgainAsync();

        due.WaitForAssertion(() => Assert.DoesNotContain("today", due.Find(".due-when").TextContent));
        list.WaitForAssertion(() => Assert.Single(Server.CallsTo<IPortfolioService>(service => service.GetPortfoliosAsync(default))));
    }

    private static string[] DecisionDays(IRenderedComponent<ProjectPage> page) =>
        page.FindAll(".decision-table .item-cell.whitespace-nowrap").Select(cell => cell.TextContent).ToArray();

    private void AnswerSettings(CalendarSettings settings) =>
        Server.Answer<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default), settings);

    /// <summary>One decision taken on the organisation's today and one the day before.</summary>
    private void AnswerDecisions()
    {
        RecordedDecisionSummary[] recorded = [new(5, DefaultServerAnswers.LAUNCH, "Ship in May", TODAY, [SARA]), new(6, DefaultServerAnswers.LAUNCH, "Ship on Monday", TODAY.AddDays(-1), [SARA])];
        Server.Answer<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default),
            new ProjectDecisions(recorded.Select(ProjectDecisionEntry.From).ToList(), [SARA], false, false, new([], 0, false), new([], 0, false)));
    }

    /// <summary>One item that came after midnight in Riyadh and one from the hour before, both at midday in Honolulu.</summary>
    private void AnswerInbox() =>
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default), queue => queue == InboxQueue.AssignedToMe
            ?
            [
                new InboxItemView(1, NoticeKind.Assigned, SARA.AsActor(), null, null, "Sara Nasser assigned you Rig the cape", NOW.AddHours(-1), false),
                new InboxItemView(2, NoticeKind.Assigned, SARA.AsActor(), null, null, "Sara Nasser assigned you Colour the mask", NOW.AddHours(-2), false),
            ]
            : []);

    private IRenderedComponent<ProjectPage> ShowProject(string query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) + query);
        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }

    /// <summary>A clock whose timers stand still while <see cref="Now" /> moves, as on a computer asleep.</summary>
    private sealed class SleepingClock(DateTimeOffset now) : FakeTimeProvider(now)
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
