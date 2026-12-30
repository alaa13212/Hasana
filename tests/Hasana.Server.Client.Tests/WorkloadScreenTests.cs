using Bunit;
using Hasana.Application.Capacity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Capacity;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class WorkloadScreenTests : LocalisedContextBase
{
    private const long ART = 1;
    private const long DESIGN = 7;
    private const long PROGRAMME = 30;

    private static readonly DateOnly WEEK = new(2026, 12, 6);

    private static readonly DayOfWeek[] SUNDAY_TO_THURSDAY = [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    private static readonly PersonSummary MONA = new(4, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly PersonSummary DINA = new(8, "Dina Al-Otaibi", "dina@alnoor.example");

    private static readonly WorkloadTask[] TASKS =
    [
        new(10, "Sketch the hero", "Spring release", WEEK.AddDays(-5), WEEK.AddDays(2), WorkloadTaskKind.InView),
        new(11, "Rig", "Spring release", WEEK.AddDays(1), WEEK.AddDays(8), WorkloadTaskKind.InView),
        new(12, "Brochure", "Campaign", WEEK.AddDays(3), WEEK.AddDays(3), WorkloadTaskKind.Other),
        new(null, null, null, WEEK.AddDays(4), WEEK.AddDays(40), WorkloadTaskKind.Private),
    ];

    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserStorage _storage = new();

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    public WorkloadScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<TimeProvider>(_clock);
        Answer(new WorkloadWeek(WEEK, 4, 2, 1), new WorkloadWeek(WEEK.AddDays(7), 1, 0, 0), new WorkloadWeek(WEEK.AddDays(14), 0, 0, 0));
    }

    [Theory]
    [InlineData("en", "Workload", "6 a week", "Work in this view", "Other work", "Private tasks", "Over capacity")]
    [InlineData("ar", "عبء العمل", "السعة: 6 في الأسبوع", "عمل هذا العرض", "عمل آخر", "مهام خاصة", "تجاوز السعة")]
    public void The_grid_shows_each_member_by_week_with_their_capacity_and_a_legend(string code, string title, string capacity, string view, string other, string hidden, string over)
    {
        UseLanguage(code);

        IRenderedComponent<WorkloadPage> page = RenderPage();

        Assert.Equal("Art", page.Find("h1").TextContent.Trim());
        Assert.Equal(title, page.Find("#team-views [aria-selected=true]").TextContent.Trim());
        Assert.Equal("Art", page.Find("#workload-team-1 h2").TextContent.Trim());
        Assert.Equal("Mona Al-Saud", page.Find("#workload-member-1-4 .workload-person").TextContent.Trim());
        Assert.Equal(capacity, Plain(page.Find("#workload-member-1-4 .workload-capacity").TextContent));
        Assert.Equal([view, other, hidden, over], page.FindAll(".workload-legend > span").Select(item => item.TextContent.Trim()));
        Assert.Equal("7/6", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent);
        Assert.Empty(page.FindAll("#workload-cell-1-4-2026-12-20 .workload-count"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public void Weeks_run_left_to_right_and_names_and_bars_follow_the_page(string code, string direction)
    {
        UseLanguage(code);

        IRenderedComponent<WorkloadPage> page = RenderPage();

        Assert.Equal("ltr", page.Find(".workload-scroll").GetAttribute("dir"));
        Assert.Equal(direction, page.Find("#workload-member-1-4 .workload-who").GetAttribute("dir"));
        Assert.Equal(direction, page.Find("#workload-cell-1-4-2026-12-06 .workload-load").GetAttribute("dir"));
    }

    [Fact]
    public void Work_past_the_capacity_is_drawn_apart_and_the_week_is_marked_over_with_no_block()
    {
        UseLanguage("en");

        IRenderedComponent<WorkloadPage> page = RenderPage();

        Assert.Equal(["is-view 0% 57.14%", "is-other 57.14% 28.57%", "is-over 85.71% 14.29%"], Segments(page, "2026-12-06"));
        Assert.Equal(["is-view 0% 16.67%"], Segments(page, "2026-12-13"));
        Assert.Contains("is-over", page.Find("#workload-cell-1-4-2026-12-06 .workload-load").ClassList);
        Assert.DoesNotContain("is-over", page.Find("#workload-cell-1-4-2026-12-13 .workload-load").ClassList);
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void The_arrows_move_the_weeks_by_one_and_the_address_names_the_first()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        page.Find("#workload-next").Click();
        string next = navigation.Uri;
        page.Find("#workload-previous").Click();

        Assert.EndsWith("week=2026-12-13", next);
        Assert.EndsWith("week=2026-11-29", navigation.Uri);
    }

    [Fact]
    public async Task A_live_update_reads_the_Workload_again()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        Answer(new WorkloadWeek(WEEK, 2, 0, 0));

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Workload, ART)));

        page.WaitForAssertion(() => Assert.Equal("2/6", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent));
    }

    [Theory]
    [InlineData("en", "Task count", "Story points")]
    [InlineData("ar", "عدد المهام", "Story points")]
    public void The_measure_menu_offers_task_count_and_each_number_field_name_as_addresses(string code, string taskCount, string field)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-measure").Click();

        page.WaitForAssertion(() => Assert.Equal([taskCount, field], page.FindAll("#workload-measures a").Select(option => option.TextContent.Trim())));
        Assert.Equal(taskCount, page.Find("#workload-measure").TextContent.Trim());
        Assert.Equal("page", page.Find("#workload-measure-0").GetAttribute("aria-current"));
        Assert.EndsWith("?field=Story%20points", page.Find("#workload-measure-1").GetAttribute("href"));
    }

    [Fact]
    public void A_failed_read_of_the_measures_leaves_the_menu_offering_the_known_ones()
    {
        UseLanguage("en");
        Answer(new WorkloadSetup(WeeklyCapacityMeasure.OfNumber("Story points"), null), new WorkloadWeek(WEEK, 1, 0, 0));
        Server.Fault<IWeeklyCapacityService, IReadOnlyList<WeeklyCapacityLine>>(service => service.GetDefaultsAsync(default), new InvalidOperationException("Down"));
        IRenderedComponent<WorkloadPage> page = RenderPage(field: "Story points");

        page.Find("#workload-measure").Click();

        page.WaitForAssertion(() => Assert.Equal(["Task count", "Story points"], page.FindAll("#workload-measures a").Select(option => option.TextContent.Trim())));
    }

    [Fact]
    public void A_read_of_the_measures_that_never_answers_is_given_up_and_leaves_the_known_ones()
    {
        UseLanguage("en");
        TaskCompletionSource<IReadOnlyList<WeeklyCapacityLine>> held = Server.Hold<IWeeklyCapacityService, IReadOnlyList<WeeklyCapacityLine>>(service => service.GetDefaultsAsync(default));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-measure").Click();
        _clock.Advance(WorkloadMeasureMenu.READ_LIMIT);
        page.WaitForAssertion(() => Assert.Single(Server.CallsTo<IWeeklyCapacityService>(service => service.GetDefaultsAsync(default))));
        held.SetResult([new WeeklyCapacityLine(WeeklyCapacityMeasure.TASK_COUNT, 6, null), new WeeklyCapacityLine(WeeklyCapacityMeasure.OfNumber("Story points"), null, null)]);

        page.WaitForAssertion(() => Assert.Equal(["Task count"], page.FindAll("#workload-measures a").Select(option => option.TextContent.Trim())));
    }

    [Theory]
    [InlineData("en", "2 with no value")]
    [InlineData("ar", "بلا قيمة: 2")]
    public void A_field_with_no_capacity_shows_sums_with_no_capacity_line_and_the_tasks_with_no_value(string code, string unvalued)
    {
        UseLanguage(code);
        Answer(new WorkloadSetup(WeeklyCapacityMeasure.OfNumber("Story points"), null),
            new WorkloadWeek(WEEK, 7.5m, 0, 0, 2), new WorkloadWeek(WEEK.AddDays(7), 2.5m, 0, 0));

        IRenderedComponent<WorkloadPage> page = RenderPage(field: "Story points");

        Assert.Equal("Story points", page.Find("#workload-measure").TextContent.Trim());
        Assert.Contains("\u2068Story points\u2069", page.Find("#workload-measure").GetAttribute("aria-label"), StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#workload-member-1-4 .workload-capacity"));
        Assert.Equal("7.5", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent);
        Assert.Equal(unvalued, page.Find("#workload-cell-1-4-2026-12-06 .workload-unvalued").TextContent);
        Assert.Empty(page.FindAll("#workload-cell-1-4-2026-12-13 .workload-unvalued"));
        Assert.Equal(["is-view 0% 33.33%"], Segments(page, "2026-12-13"));
        Assert.Empty(page.FindAll(".workload-load.is-over"));
        Assert.Empty(page.FindAll(".workload-legend .is-over"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_field_with_a_capacity_shows_it_under_the_name_and_in_each_week()
    {
        UseLanguage("en");
        Answer(new WorkloadSetup(WeeklyCapacityMeasure.OfNumber("Story points"), 12.5m), new WorkloadWeek(WEEK, 15, 0, 0));

        IRenderedComponent<WorkloadPage> page = RenderPage(field: "Story points");

        Assert.Equal("12.5 a week", Plain(page.Find("#workload-member-1-4 .workload-capacity").TextContent));
        Assert.Equal("15/12.5", page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent);
        Assert.Contains("is-over", page.Find("#workload-cell-1-4-2026-12-06 .workload-load").ClassList);
        Assert.Equal("Story points: 15 of 12.5. Work in this view: 15. Other work: 0. Private tasks: 0.", Plain(page.Find("#workload-cell-1-4-2026-12-06 svg").GetAttribute("aria-label")!));
    }

    [Fact]
    public void The_address_field_is_asked_of_the_server()
    {
        UseLanguage("en");
        WorkloadQuery? asked = null;
        Server.Answer<IWorkloadService, WorkloadQuery, WorkloadDetail>(service => service.GetAsync(default!, default), query =>
        {
            asked = query;
            return Workload(new WorkloadSetup(WeeklyCapacityMeasure.OfNumber(query.FieldName), null), [new WorkloadWeek(WEEK, 1, 0, 0)]);
        });

        RenderPage(field: "Story points");

        Assert.Equal((WeeklyCapacityMeasureKind.NumberField, "Story points"), (asked!.Kind, asked.FieldName));
    }

    [Theory]
    [InlineData("en", "Effort (hours)", "24h 30m/40h", "40h a week")]
    [InlineData("ar", "Effort (بالساعات)", "24 س 30 د/40 س", "السعة: 40 س في الأسبوع")]
    public void A_Duration_field_is_measured_in_hours_and_minutes_and_has_an_address_of_its_own(string code, string name, string load, string capacity)
    {
        UseLanguage(code);
        WorkloadQuery? asked = null;
        Server.Answer<IWorkloadService, WorkloadQuery, WorkloadDetail>(service => service.GetAsync(default!, default), query =>
        {
            asked = query;
            return Workload(new WorkloadSetup(WeeklyCapacityMeasure.OfDuration("Effort"), 40), [new WorkloadWeek(WEEK, 24.5m, 0, 0)]);
        });
        Server.Answer<IWeeklyCapacityService, IReadOnlyList<WeeklyCapacityLine>>(service => service.GetDefaultsAsync(default),
            [new WeeklyCapacityLine(WeeklyCapacityMeasure.TASK_COUNT, 6, null), new WeeklyCapacityLine(WeeklyCapacityMeasure.OfNumber("Effort"), null, null), new WeeklyCapacityLine(WeeklyCapacityMeasure.OfDuration("Effort"), 40, null)]);
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(navigation.GetUriWithQueryParameter("duration", "Effort"));

        IRenderedComponent<WorkloadPage> page = RenderPage();

        Assert.Equal((WeeklyCapacityMeasureKind.DurationField, "Effort"), (asked!.Kind, asked.FieldName));
        Assert.Equal(load, page.Find("#workload-cell-1-4-2026-12-06 .workload-count").TextContent);
        Assert.Equal(capacity, Plain(page.Find("#workload-member-1-4 .workload-capacity").TextContent));
        page.Find("#workload-measure").Click();
        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll("#workload-measures a").Count));
        Assert.Equal(["Effort", name], page.FindAll("#workload-measures a").Skip(1).Select(option => Plain(option.TextContent)));
        Assert.Equal(["field=Effort", "duration=Effort"], page.FindAll("#workload-measures a").Skip(1).Select(option => option.GetAttribute("href")!.Split('?')[1]));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Only members of the team or a team above it, and workspace admins, can open its workload.")]
    [InlineData("ar", "يستطيع أعضاء الفريق أو فريق أعلى منه ومسؤولو مساحة العمل فقط فتح عبء عمله.")]
    public void Someone_who_may_not_open_it_is_told_why(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<IWorkloadService>(service => service.GetAsync(default!, default), Refusal.WorkloadNotAllowed);

        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));

        page.WaitForAssertion(() => Assert.Equal(message, page.Find("[role=alert]").TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Workload", "Portfolios")]
    [InlineData("ar", "عبء العمل", "المحافظ")]
    public void A_portfolios_Workload_groups_its_rows_by_team_with_no_Intake_row_and_watches_the_portfolio(string code, string title, string portfolios)
    {
        UseLanguage(code);
        WorkloadQuery? asked = null;
        Server.Answer<IWorkloadService, WorkloadQuery, WorkloadDetail>(service => service.GetAsync(default!, default), query =>
        {
            asked = query;
            return PortfolioWorkload(
            [
                new WorkloadGroup(ART, "Art", [new WorkloadMember(MONA, 6, [new WorkloadWeek(WEEK, 1, 0, 0)], [])], null),
                new WorkloadGroup(DESIGN, "Design", [new WorkloadMember(DINA, 6, [new WorkloadWeek(WEEK, 2, 0, 0)], [])], null),
            ]);
        });

        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.PortfolioId, PROGRAMME));
        page.WaitForElement("#workload-member-1-4");

        Assert.Equal(WorkloadScope.OfPortfolio(PROGRAMME), asked!.Scope);
        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal([portfolios, "Programme"], page.FindAll(".breadcrumbs a").Select(link => link.TextContent.Trim()));
        Assert.Equal("/portfolios/30", page.FindAll(".breadcrumbs a")[1].GetAttribute("href"));
        Assert.Equal(["Art", "Design"], page.FindAll(".workload-group h2").Select(name => name.TextContent.Trim()));
        Assert.Equal("2/6", page.Find("#workload-cell-7-8-2026-12-06 .workload-count").TextContent);
        Assert.Empty(page.FindAll(".workload-intake-name"));
        Assert.Contains(new LiveItem(LiveItemKind.PortfolioWorkload, PROGRAMME), _feed.Watching);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No open tasks with a Due date assigned to active people in the projects of this portfolio you can see.")]
    [InlineData("ar", "لا توجد مهام مفتوحة لها تاريخ استحقاق ومسندة إلى أشخاص نشطين في مشاريع هذه المحفظة التي يمكنك رؤيتها.")]
    public void A_portfolio_with_no_dated_work_of_active_people_says_so(string code, string message)
    {
        UseLanguage(code);
        Server.Answer<IWorkloadService, WorkloadQuery, WorkloadDetail>(service => service.GetAsync(default!, default), _ => PortfolioWorkload([]));

        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.PortfolioId, PROGRAMME));

        page.WaitForAssertion(() => Assert.Equal(message, page.Find("#workload-empty").TextContent));
        Assert.Empty(page.FindAll("#workload-grid"));
    }

    [Fact]
    public void The_team_page_links_to_the_Workload_and_the_Report_beside_it_only_for_those_who_may_open_them()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => new TeamRights(TeamRole.Member, team.Id == ART ? TeamRight.SeeWorkload : TeamRight.None)));

        IRenderedComponent<TeamPage> seen = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, ART));
        IRenderedComponent<TeamPage> unseen = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.CHARACTERS));

        seen.WaitForAssertion(() => Assert.Equal("/teams/1/workload", seen.Find("#team-workload").GetAttribute("href")));
        Assert.Equal("/teams/1/report", seen.Find("#team-workload + #team-calendar + #team-report").GetAttribute("href"));
        unseen.WaitForAssertion(() => Assert.Empty(unseen.FindAll("#team-workload, #team-report")));
    }

    [Theory]
    [InlineData("en", "\u2066", "Private task")]
    [InlineData("ar", "\u2067", "مهمة خاصة")]
    public void Clicking_a_person_opens_their_row_with_task_bars_on_the_days_they_span_stacked_when_they_overlap_or_the_name_beside_a_short_one_would_meet_the_next(string code, string towards, string hidden)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();
        Assert.Empty(page.FindAll("#workload-tasks-1-4"));

        page.Find("#workload-toggle-1-4").Click();

        Assert.Equal("true", page.Find("#workload-toggle-1-4").GetAttribute("aria-expanded"));
        Assert.Equal("ltr", page.Find("#workload-tasks-1-4").Closest(".workload-scroll")!.GetAttribute("dir"));
        Assert.Equal(
        [
            "is-view --from: 1; --to: 4; --row: 1; --name-days: 21|Sketch the hero|" + towards + "\u2068Sketch the hero\u2069 · \u2068Spring release\u2069\u2069",
            "is-view --from: 2; --to: 10; --row: 2; --name-days: 20|Rig|" + towards + "\u2068Rig\u2069 · \u2068Spring release\u2069\u2069",
            "is-other --from: 4; --to: 5; --row: 3; --name-days: 18|Brochure · Campaign|" + towards + "\u2068Brochure\u2069 · \u2068Campaign\u2069\u2069",
            "is-private --from: 5; --to: 22; --row: 4; --name-days: 17|" + hidden + "|" + towards + "\u2068" + hidden + "\u2069\u2069",
        ], page.FindAll("#workload-tasks-1-4 .workload-task").Select(bar =>
            $"{bar.ClassList[^1]} {bar.GetAttribute("style")}|{string.Join(' ', bar.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}|{bar.GetAttribute("title")}"));
        Assert.All(page.FindAll("#workload-tasks-1-4 .workload-task-label [dir]"), name => Assert.Equal("auto", name.GetAttribute("dir")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public void A_bar_runs_left_to_right_as_its_weeks_do_while_its_name_follows_the_page(string code, string direction)
    {
        UseLanguage(code);
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-toggle-1-4").Click();

        Assert.All(page.FindAll("#workload-tasks-1-4 .workload-task"), bar => Assert.Equal("ltr", bar.Closest("[dir]")!.GetAttribute("dir")));
        Assert.Equal(TASKS.Length, page.FindAll("#workload-tasks-1-4 .workload-task-label").Count);
        Assert.All(page.FindAll("#workload-tasks-1-4 .workload-task-label"), label => Assert.Equal(direction, label.GetAttribute("dir")));
    }

    [Fact]
    public void A_short_bar_at_the_end_of_the_weeks_has_its_name_before_it_on_days_its_row_keeps_clear()
    {
        UseLanguage("en");
        Answer(
        [
            new WorkloadTask(10, "Sketch", null, WEEK, WEEK, WorkloadTaskKind.InView),
            new WorkloadTask(11, "Rig", null, WEEK.AddDays(6), WEEK.AddDays(6), WorkloadTaskKind.InView),
            new WorkloadTask(12, "Ink", null, WEEK.AddDays(13), WEEK.AddDays(13), WorkloadTaskKind.InView),
            new WorkloadTask(13, "Print", null, WEEK.AddDays(13), WEEK.AddDays(20), WorkloadTaskKind.InView),
        ], new WorkloadWeek(WEEK, 2, 0, 0), new WorkloadWeek(WEEK.AddDays(7), 2, 0, 0));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-toggle-1-4").Click();

        Assert.Equal(
        [
            "False --from: 1; --to: 2; --row: 1; --name-days: 6",
            "False --from: 7; --to: 8; --row: 1; --name-days: 8",
            "True --from: 14; --to: 15; --row: 2; --name-days: 6",
            "True --from: 14; --to: 15; --row: 3; --name-days: 6",
        ], page.FindAll("#workload-tasks-1-4 .workload-task").Select(bar => $"{bar.ClassList.Contains("is-named-before")} {bar.GetAttribute("style")}"));
    }

    [Fact]
    public void The_days_outside_the_work_week_are_shaded_through_every_row()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-toggle-1-4").Click();

        Assert.Equal(["6 4", "7 4", "13 4", "14 4", "20 4", "21 4"], page.FindAll("#workload-tasks-1-4 .workload-day-off").Select(day =>
            string.Join(' ', day.GetAttribute("style")!.Split(';').Select(part => part.Split(':')[1].Trim()))));
    }

    [Fact]
    public void Tapping_a_bar_shows_its_whole_name_and_tapping_again_cuts_it()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        page.Find("#workload-tasks-1-4 .workload-task").Click();
        bool isShown = page.Find("#workload-tasks-1-4 .workload-task").ClassList.Contains("is-shown");
        page.Find("#workload-tasks-1-4 .workload-task").Click();

        Assert.True(isShown);
        Assert.DoesNotContain("is-shown", page.Find("#workload-tasks-1-4 .workload-task").ClassList);
    }

    [Fact]
    public async Task A_name_shown_whole_stays_so_when_a_live_update_changes_the_next_bar_of_its_row()
    {
        UseLanguage("en");
        WorkloadTask sketch = new(10, "Sketch", null, WEEK, WEEK, WorkloadTaskKind.InView);
        WorkloadTask rig = new(11, "Rig", null, WEEK.AddDays(6), WEEK.AddDays(6), WorkloadTaskKind.InView);
        WorkloadWeek[] weeks = [new(WEEK, 2, 0, 0), new(WEEK.AddDays(7), 0, 0, 0)];
        Answer([sketch, rig], weeks);
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();
        page.Find("#workload-tasks-1-4 .workload-task").Click();
        Answer([sketch, rig with { StartDate = WEEK.AddDays(7), DueDate = WEEK.AddDays(7) }], weeks);

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Workload, ART)));

        page.WaitForAssertion(() => Assert.Contains("--name-days: 7", page.Find("#workload-tasks-1-4 .workload-task").GetAttribute("style"), StringComparison.Ordinal));
        Assert.Equal([true, false], page.FindAll("#workload-tasks-1-4 .workload-task").Select(bar => bar.ClassList.Contains("is-shown")));
    }

    [Fact]
    public async Task Of_two_private_bars_on_the_same_days_only_the_one_tapped_shows_its_whole_name()
    {
        UseLanguage("en");
        WorkloadTask hidden = new(null, null, null, WEEK, WEEK, WorkloadTaskKind.Private);
        Answer([hidden, hidden], new WorkloadWeek(WEEK, 0, 0, 2));
        IRenderedComponent<WorkloadPage> page = RenderPage();
        page.Find("#workload-toggle-1-4").Click();

        page.FindAll("#workload-tasks-1-4 .workload-task")[1].Click();
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Workload, ART)));

        Assert.Equal([false, true], page.FindAll("#workload-tasks-1-4 .workload-task").Select(bar => bar.ClassList.Contains("is-shown")));
    }

    [Fact]
    public void A_row_with_no_tasks_in_the_weeks_shown_says_so()
    {
        UseLanguage("en");
        Answer(TASKS.Select(task => task with { StartDate = WEEK.AddDays(60), DueDate = WEEK.AddDays(61) }).ToArray(), new WorkloadWeek(WEEK, 0, 0, 0));
        IRenderedComponent<WorkloadPage> page = RenderPage();

        page.Find("#workload-toggle-1-4").Click();

        Assert.Empty(page.FindAll("#workload-tasks-1-4 .workload-task"));
        Assert.Equal("No tasks in these weeks", page.Find("#workload-tasks-1-4 .workload-empty").TextContent.Trim());
    }

    [Fact]
    public void Rows_start_as_the_viewer_last_left_them()
    {
        UseLanguage("en");
        IRenderedComponent<WorkloadPage> first = RenderPage();
        first.Find("#workload-toggle-1-4").Click();
        IRenderedComponent<WorkloadPage> opened = RenderPage();
        opened.WaitForElement("#workload-tasks-1-4");
        opened.Find("#workload-toggle-1-4").Click();

        IRenderedComponent<WorkloadPage> closed = RenderPage();

        Assert.Empty(opened.FindAll("#workload-tasks-1-4"));
        Assert.Empty(closed.FindAll("#workload-tasks-1-4"));
    }

    private static IEnumerable<string> Segments(IRenderedComponent<WorkloadPage> page, string week) =>
        page.FindAll($"#workload-cell-1-4-{week} rect")
            .Select(rect => $"{rect.ClassList[^1]} {rect.GetAttribute("x")} {rect.GetAttribute("width")}");

    /// <summary><paramref name="text" /> without the marks that keep its direction.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private IRenderedComponent<WorkloadPage> RenderPage(string? field = null)
    {
        if (field is not null)
        {
            NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
            navigation.NavigateTo(navigation.GetUriWithQueryParameter("field", field));
        }

        IRenderedComponent<WorkloadPage> page = Render<WorkloadPage>(parameters => parameters.Add(shown => shown.TeamId, ART));
        page.WaitForElement("#workload-member-1-4");
        return page;
    }

    private void Answer(params WorkloadWeek[] weeks) => Answer(TASKS, weeks);

    private void Answer(IReadOnlyList<WorkloadTask> tasks, params WorkloadWeek[] weeks) => Answer(new WorkloadSetup(WeeklyCapacityMeasure.TASK_COUNT, 6, tasks), weeks);

    private void Answer(WorkloadSetup setup, params WorkloadWeek[] weeks) =>
        Server.Answer<IWorkloadService, WorkloadQuery, WorkloadDetail>(service => service.GetAsync(default!, default), _ => Workload(setup, weeks));

    private static WorkloadDetail Workload(WorkloadSetup setup, IReadOnlyList<WorkloadWeek> weeks) =>
        new(WorkloadScope.OfTeam(ART), "Art", setup.Measure, weeks.Select(week => week.Start).ToList(), WEEK, SUNDAY_TO_THURSDAY,
            [new WorkloadGroup(ART, "Art", [new WorkloadMember(MONA, setup.Capacity, weeks, setup.Tasks ?? [])], new WorkloadIntake([], default))]);

    private static WorkloadDetail PortfolioWorkload(IReadOnlyList<WorkloadGroup> groups) =>
        new(WorkloadScope.OfPortfolio(PROGRAMME), "Programme", WeeklyCapacityMeasure.TASK_COUNT, [WEEK], WEEK, SUNDAY_TO_THURSDAY, groups);

    /// <summary>What a stubbed Workload is measured in, Mona's capacity in it and her tasks, none when not given.</summary>
    private sealed record WorkloadSetup(WeeklyCapacityMeasure Measure, decimal? Capacity, IReadOnlyList<WorkloadTask>? Tasks = null);
}
