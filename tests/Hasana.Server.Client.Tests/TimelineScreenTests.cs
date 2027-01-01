using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineScreenTests : DatedTasksContextBase
{
    private const long DROPPED = 33;
    private const long POLISH = 5;
    private const long EMPTY = 6;
    private const long OTHER = 2;
    private const int MOST_DAYS = 2400;

    private static readonly DateOnly START = new(2026, 11, 2);
    private static readonly DateOnly FIRST_FINISH = new(2026, 11, 30);
    private static readonly DateOnly FINISH = new(2026, 12, 3);

    private static readonly SectionView DESIGN = new(null, null,
    [
        new TaskRow(SKETCH, "Sketch the hero", WorkStatus.InProgress, 0, MONA, StartDate: new DateOnly(2026, 12, 6), DueDate: new DateOnly(2026, 12, 10), PushCount: 2),
        new TaskRow(PAINT, "رسم الخلفية", WorkStatus.InReview, 0, MONA, StartDate: new DateOnly(2026, 12, 1), DueDate: new DateOnly(2026, 12, 7), IsPaused: true),
        new TaskRow(UNDATED, "Someday", WorkStatus.ToDo, 0),
    ]);

    private static readonly SectionView POLISHING = new(POLISH, "Polish",
    [
        new TaskRow(LATE_TASK, "Review shots", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 6), IsLate: true),
        new TaskRow(DONE_TASK, "Rig", WorkStatus.Done, 0, MONA, StartDate: new DateOnly(2026, 11, 3), DueDate: new DateOnly(2026, 11, 5)),
        new TaskRow(BETA, "Beta", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 20), IsMilestone: true),
        new TaskRow(KICK_OFF, "Kick-off", WorkStatus.Done, 0, DueDate: new DateOnly(2026, 11, 2), IsMilestone: true),
        new TaskRow(SIGN_OFF, "Sign-off", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 1), IsLate: true, IsMilestone: true),
        new TaskRow(DROPPED, "Demo", WorkStatus.Rejected, 0, DueDate: new DateOnly(2026, 12, 2), IsMilestone: true),
    ]);

    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Dates = new ProjectDates(START, FINISH, FIRST_FINISH, IsLate: true),
        Sections = [DESIGN, POLISHING, new SectionView(EMPTY, "Later", [])],
    };

    public TimelineScreenTests()
    {
        DefaultServerAnswers.AnswerProject(Server, LAUNCH);
    }

    [Theory]
    [InlineData("en", "Timeline", "No section")]
    [InlineData("ar", "خط زمني", "بلا قسم")]
    public void A_Delivery_project_lays_its_dated_tasks_out_as_bars_under_their_sections(string code, string tab, string noSection)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(tab, page.Find("#view-timeline").TextContent.Trim());
        Assert.Equal("true", page.Find("#view-timeline").GetAttribute("aria-selected"));
        Assert.Equal([noSection, "Polish", "Later"], page.FindAll(".timeline-canvas .timeline-section").Select(section => section.TextContent.Trim()));
        Assert.Equal(
            [null, "timeline-task-20", "timeline-task-21", null, "timeline-task-23", "timeline-task-24", "timeline-task-30", "timeline-task-31", "timeline-task-32", "timeline-task-33", null],
            page.FindAll(".timeline-canvas .timeline-row").Select(row => row.QuerySelector(".timeline-task")?.Id));
        Assert.Equal(["--top: 0px", "--top: 36px", "--top: 72px", "--top: 108px"], page.FindAll(".timeline-canvas .timeline-row").Take(4).Select(row => row.GetAttribute("style")));
        Assert.DoesNotContain("Someday", page.Find("#timeline-scroll").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_bar_spans_its_days_and_a_task_with_no_start_date_its_Due_date_alone()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal("--x: 1428px; --w: 170px", page.Find("#timeline-task-20").GetAttribute("style"));
        Assert.Equal("--x: 1428px; --w: 34px", page.Find("#timeline-task-23").GetAttribute("style"));
        Assert.Equal("--x: 1921px; --w: 0px", page.Find("#timeline-task-30").GetAttribute("style"));
    }

    [Theory]
    [InlineData("en", "Due date paused", "Late", "Milestone", "Done")]
    [InlineData("ar", "تاريخ الاستحقاق متوقف مؤقتًا", "متأخرة", "معلم", "تم")]
    public void Bars_and_diamonds_tell_paused_late_completed_and_reached_apart(string code, string paused, string late, string milestone, string done)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(["is-paused"], States(page, PAINT));
        Assert.Equal(paused, page.Find("#timeline-task-21 .timeline-pause").GetAttribute("title"));
        Assert.Empty(page.FindAll("#timeline-task-20 .timeline-pause"));
        Assert.Equal(["is-late"], States(page, LATE_TASK));
        Assert.Contains(late, page.Find("#timeline-task-23").TextContent);
        Assert.Equal(["is-completed"], States(page, DONE_TASK));
        Assert.Contains(done, page.Find("#timeline-task-24").TextContent);
        Assert.Equal(["is-milestone"], States(page, BETA));
        Assert.Contains(milestone, page.Find("#timeline-task-30").TextContent);
        Assert.Equal(["is-milestone", "is-reached"], States(page, KICK_OFF));
        Assert.Equal(["is-late", "is-milestone"], States(page, SIGN_OFF));
        Assert.Equal(["is-completed", "is-milestone"], States(page, DROPPED));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Each_bar_has_its_name_assignee_dates_and_badges_beside_it_in_a_chart_that_runs_left_to_right(string code)
    {
        string direction = UseLanguage(code).HtmlDirection;

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal("ltr", page.Find("#timeline-scroll").GetAttribute("dir"));
        Assert.Equal("Sketch the hero", page.Find("#timeline-task-20 .timeline-label bdi").TextContent);
        Assert.Equal("Mona Al-Saud", page.Find("#timeline-task-20 .avatar-initials").GetAttribute("aria-label"));
        Assert.Contains(code == "en" ? "2" : "مرتين", page.Find("#timeline-task-20 .badge").TextContent);
        Assert.Equal(direction, page.Find("#timeline-task-20 .timeline-badges").GetAttribute("dir"));
        Assert.Contains(Written(new DateOnly(2026, 12, 10)), page.Find("#timeline-task-20").GetAttribute("title"));
    }

    [Fact]
    public void Today_and_the_projects_dates_stand_as_lines_with_the_first_Target_finish_apart_once_moved()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal("--x: 1513px", page.Find("#timeline-today-line").GetAttribute("style"));
        Assert.Equal("--x: 272px", page.Find("#timeline-start").GetAttribute("style"));
        Assert.Equal("--x: 1360px", page.Find("#timeline-target-finish").GetAttribute("style"));
        Assert.Contains("is-late", page.Find("#timeline-target-finish").ClassList);
        Assert.Equal("--x: 1258px", page.Find("#timeline-first-target-finish").GetAttribute("style"));
        Assert.Equal(["Start date", "First Target finish", "Target finish"], page.FindAll(".timeline-flag").Select(flag => flag.TextContent.Trim()));

        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Dates = new ProjectDates(null, FINISH, FINISH, IsLate: false) });
        IRenderedComponent<ProjectPage> unmoved = ShowTimeline();

        Assert.Empty(unmoved.FindAll("#timeline-start, #timeline-first-target-finish"));
        Assert.DoesNotContain("is-late", unmoved.Find("#timeline-target-finish").ClassList);
    }

    [Theory]
    [InlineData("en", "Days", "Weeks", "Months", "December 2026")]
    [InlineData("ar", "أيام", "أسابيع", "أشهر", "ديسمبر 2026")]
    public void The_zoom_switches_between_days_weeks_and_months(string code, string days, string weeks, string months, string december)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal([days, weeks, months], page.FindAll("#timeline-zoom input").Select(choice => choice.GetAttribute("aria-label")));
        Assert.Contains(december, page.FindAll(".timeline-upper").Select(mark => mark.TextContent.Trim()));
        Assert.StartsWith("8", page.Find(".timeline-lower.is-today").TextContent.Trim());

        page.Find("#timeline-zoom-Weeks").Change(true);

        Assert.Equal("--x: 686px; --w: 70px", page.Find("#timeline-task-20").GetAttribute("style"));
        Assert.Contains("6", page.FindAll(".timeline-lower").Select(mark => mark.TextContent.Trim()));

        page.Find("#timeline-zoom-Months").Change(true);

        Assert.Equal("--x: 350px; --w: 25px", page.Find("#timeline-task-20").GetAttribute("style"));
        Assert.Equal("--x: 180px", page.Find("#timeline-start").GetAttribute("style"));
        Assert.Contains("2026", page.FindAll(".timeline-upper").Select(mark => mark.TextContent.Trim()));
    }

    [Fact]
    public async Task The_browser_remembers_the_zoom_last_chosen_for_each_project()
    {
        UseLanguage("en");
        StubBrowserStorage storage = new();
        Services.AddSingleton<IBrowserStorage>(storage);
        ShowTimeline().Find("#timeline-zoom-Months").Change(true);
        await DisposeComponentsAsync();

        Assert.True(ShowTimeline().Find("#timeline-zoom-Months").HasAttribute("checked"));
        await DisposeComponentsAsync();
        Server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default), query => LAUNCH with { Id = query.ProjectId });
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(OTHER));

        IRenderedComponent<ProjectPage> other = Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, OTHER));
        Assert.True(other.Find("#timeline-zoom-Days").HasAttribute("checked"));
    }

    [Fact]
    public void The_organisations_non_working_days_are_shaded()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(["--day: 5", "--day: 6"], page.FindAll(".timeline-day-off").Select(day => day.GetAttribute("style")));
    }

    [Fact]
    public async Task It_opens_a_few_days_before_today_and_stays_on_the_same_days_when_an_earlier_task_arrives()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Single(Elements.Opened, "timeline-scroll");
        Assert.Equal("1326", page.Find("#timeline-scroll").GetAttribute("data-opens-at"));

        TaskRow earlier = new(40, "Brief", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 10, 26));
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [DESIGN with { Tasks = [earlier] }] });
        await page.InvokeAsync(() => Feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Equal([("timeline-scroll", 238)], Elements.ScrolledBy));
        Assert.Single(page.FindAll("#timeline-task-40"));
        Assert.Single(Elements.Opened, "timeline-scroll");
        Assert.Empty(Elements.ScrolledTo);

        page.Find("#timeline-today").Click();

        Assert.Equal([("timeline-scroll", 1564)], Elements.ScrolledTo);
    }

    [Fact]
    public void Show_offers_all_tasks_or_the_incomplete_ones_and_a_window_shows_as_all_tasks()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default), new FoundView(new SavedViewSummary(VIEW, "Plan", false,
            new SavedViewSettings { Layout = ViewLayout.Timeline, CompletionFilter = TaskFilter.CompletedOnly, WindowDays = 7, Sort = TaskSort.DueDate })));
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?named={VIEW}");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains("view=timeline", Navigation.Uri);
        Assert.Equal((TaskFilter.All, TaskSort.Position), (ProjectLoads()[^1].Filter, ProjectLoads()[^1].Sort));
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-view"));

        page.Find("#display-button").Click();
        Assert.Equal(["All tasks", "Incomplete tasks"], page.FindAll("#task-filter input").Select(choice => choice.GetAttribute("aria-label")));
        Assert.Empty(page.FindAll("#group-done, #completion-window, [id^=task-sort-]"));
        page.Find("#task-filter-Incomplete").Change(true);

        Assert.Equal(TaskFilter.Incomplete, ProjectLoads()[^1].Filter);
        Assert.Single(page.FindAll("#reset-view"));
    }

    [Fact]
    public void The_views_filter_applies()
    {
        UseLanguage("en");
        string late = FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))!;
        Navigation.NavigateTo($"{ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH)}&filter={Uri.EscapeDataString(late)}");

        Show();

        Assert.Equal(late, FilterAddress.Write(ProjectLoads()[^1].Where));
    }

    [Fact]
    public void A_Backlog_has_no_Timeline_and_shows_its_List_at_the_Timelines_address()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Kind = ProjectKind.Backlog });

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Empty(page.FindAll("#view-timeline, #timeline"));
        Assert.Equal("true", page.Find("#view-list").GetAttribute("aria-selected"));
        Assert.Single(page.FindAll("#task-list"));
    }

    [Theory]
    [InlineData("en", "Name", "Assignee", "Due date")]
    [InlineData("ar", "الاسم", "المُسنَد إليه", "تاريخ الاستحقاق")]
    public void The_grid_beside_the_canvas_lists_each_task_with_its_assignee_and_dates(string code, params string[] columns)
    {
        string direction = UseLanguage(code).HtmlDirection;

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(direction, page.Find("#timeline-grid").GetAttribute("dir"));
        Assert.Equal("ltr", page.Find(".timeline-grid").Closest("[dir]")?.GetAttribute("dir"));
        Assert.All(page.FindAll(".timeline-name"), name => Assert.Equal("ltr", name.Closest("[dir], bdi")?.GetAttribute("dir")));
        Assert.Equal(columns, page.FindAll("#timeline-grid [role=columnheader]").Select(head => head.TextContent.Trim()));
        Assert.Equal(["Sketch the hero", "Mona Al-Saud", $"6 – {Written(new DateOnly(2026, 12, 10))}"],
            page.FindAll("#timeline-grid-task-20 [role=cell]").Select(cell => cell.TextContent.Trim()));
        Assert.Equal(page.FindAll(".timeline-canvas .timeline-row").Count, page.FindAll("#timeline-grid .timeline-row").Count);
    }

    [Fact]
    public void A_Backlog_at_the_Timelines_address_loads_its_List_in_the_order_the_address_names()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Kind = ProjectKind.Backlog });
        Navigation.NavigateTo($"{ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH)}&sort={SortAddress.Write(new TaskOrdering(TaskSort.DueDate, IsDescending: true))}");

        Show();

        Assert.Equal((TaskSort.DueDate, true), (ProjectLoads()[^1].Sort, ProjectLoads()[^1].IsSortDescending));
    }

    [Fact]
    public void A_Backlog_whose_view_is_laid_out_as_a_Timeline_loads_its_List_with_the_views_completed_window()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Kind = ProjectKind.Backlog });
        Server.Answer<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default), new FoundView(new SavedViewSummary(VIEW, "Closed", false,
            new SavedViewSettings { Layout = ViewLayout.Timeline, CompletionFilter = TaskFilter.CompletedOnly, WindowDays = 7 })));
        TaskCompletionSource<ProjectDetail> first = Server.HoldNext<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default));
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?named={VIEW}");

        IRenderedComponent<ProjectPage> page = Show();
        first.SetResult(LAUNCH with { Kind = ProjectKind.Backlog });

        page.WaitForAssertion(() => Assert.Equal((TaskFilter.CompletedOnly, 7), (ProjectLoads()[^1].Filter, ProjectLoads()[^1].WindowDays)));
    }

    [Theory]
    [InlineData("#timeline-task-21")]
    [InlineData("#timeline-task-21 .timeline-task-name")]
    [InlineData("#timeline-grid-task-21 button")]
    public void A_bar_and_a_name_open_their_task_without_selecting_its_name(string target)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        page.Find(target).Click();

        Assert.Single(page.FindAll("#task-pane-heading"));
        Assert.Equal(0, Elements.Selections);
        Assert.Equal("true", page.Find("#timeline-task-21").GetAttribute("aria-current"));
    }

    [Theory]
    [InlineData("en", "No tasks with a date to show.")]
    [InlineData("ar", "لا توجد مهام لها تاريخ لعرضها.")]
    public void With_no_dated_task_it_says_so_beside_the_projects_dates(string code, string empty)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [new SectionView(null, null, [new TaskRow(UNDATED, "Someday", WorkStatus.ToDo, 0)])] });

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(empty, page.Find("#timeline-empty").TextContent.Trim());
        Assert.Single(page.FindAll("#timeline-target-finish"));
        Assert.Empty(ShowWith(LAUNCH).FindAll("#timeline-empty"));
    }

    [Fact]
    public void A_task_dated_far_beyond_the_chart_stands_at_its_edge_with_its_date()
    {
        UseLanguage("en");
        TaskRow[] far =
        [
            new(41, "Next century", WorkStatus.ToDo, 0, DueDate: new DateOnly(9999, 12, 31)),
            new(42, "Long haul", WorkStatus.ToDo, 0, StartDate: new DateOnly(2026, 12, 6), DueDate: new DateOnly(9999, 12, 31)),
            new(43, "Ancient", WorkStatus.Done, 0, DueDate: new DateOnly(1, 1, 1)),
        ];

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [new SectionView(null, null, far)] });

        Assert.Equal(["is-beyond"], States(page, 41));
        Assert.Contains("31 Dec 9999", page.Find("#timeline-task-41 .timeline-label").TextContent);
        Assert.Equal(["is-beyond"], States(page, 42));
        Assert.Contains("is-beyond", States(page, 43));
        Assert.InRange(page.FindAll(".timeline-lower").Count, 1, MOST_DAYS);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_bar_cut_at_the_edge_because_its_task_started_long_ago_has_its_start_date_beside_it(string code)
    {
        UseLanguage(code);
        DateOnly start = new(2020, 12, 31);
        DateOnly due = new(2026, 12, 10);
        TaskRow longRunning = new(44, "Long running", WorkStatus.InProgress, 0, StartDate: start, DueDate: due);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [new SectionView(null, null, [longRunning])] });

        Assert.Equal(["is-beyond"], States(page, 44));
        Assert.Equal($"{start:d} – {due:d}", page.Find("#timeline-task-44 .timeline-label > .text-muted").TextContent);
    }

    [Theory]
    [InlineData("en", "Start date", "First Target finish", "Target finish")]
    [InlineData("ar", "تاريخ البدء", "أول موعد انتهاء مستهدف", "موعد الانتهاء المستهدف")]
    public void A_project_date_far_beyond_the_chart_stands_at_its_edge_with_its_date_written(string code, params string[] names)
    {
        string direction = UseLanguage(code).HtmlDirection;
        DateOnly[] dates = [new(2020, 12, 31), new(2031, 11, 30), new(2032, 12, 3)];
        ProjectDates far = new(dates[0], dates[2], dates[1], IsLate: false);

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Dates = far });

        Assert.Equal(names.Zip(dates, (name, date) => $"{name} {date:d}"), page.FindAll(".timeline-flag").Select(flag => string.Join(' ', flag.QuerySelectorAll("bdi").Select(part => part.TextContent))));
        Assert.Equal(page.Find("#timeline-target-finish").GetAttribute("style"), page.Find("#timeline-first-target-finish").GetAttribute("style"));
        Assert.All(page.FindAll(".timeline-flag"), flag => Assert.Equal(direction, flag.GetAttribute("dir")));
        Assert.Equal([1, 2], page.FindAll(".timeline-flag-place").Select(place => place.ChildElementCount));
        Assert.Equal([false, true], page.FindAll(".timeline-flag-place").Select(place => place.ClassList.Contains("is-before")));
        Assert.InRange(page.FindAll(".timeline-lower").Count, 1, MOST_DAYS);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_task_awaiting_reassignment_has_its_badge_beside_its_bar(string code)
    {
        UseLanguage(code);
        TaskRow left = new(45, "Ink the hero", WorkStatus.ToDo, 0, MONA, IsToReassign: true, DueDate: new DateOnly(2026, 12, 10));

        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [new SectionView(null, null, [left])] });

        Assert.Single(page.FindAll("#timeline-task-45 .reassign-flag"));
        Assert.Empty(ShowWith(LAUNCH).FindAll("#timeline .reassign-flag"));
    }

    [Theory]
    [InlineData("en", "Add task")]
    [InlineData("ar", "إضافة مهمة")]
    public void A_task_is_added_by_name_and_Escape_puts_the_line_away(string code, string add)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        Assert.Equal(add, page.Find("#add-task").TextContent.Trim());

        page.Find("#add-task").Click();
        page.Find("#quick-add-none").Change("Colour the hero");
        page.Find("#quick-add-form-none").Submit();

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, (long?)null), (sent.ProjectId, sent.SectionId));
        page.Find("#quick-add-none").KeyDown("Escape");
        Assert.Empty(page.FindAll("#timeline-add"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_template_menu_of_the_add_line_names_the_section_its_task_goes_in()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(LAUNCH with { Sections = [POLISHING] });

        page.Find("#add-task").Click();

        Assert.Equal(("Add from a template", "Add from a template to \u2068Polish\u2069"),
            (page.Find("#add-task-template-button").GetAttribute("aria-label"), page.Find($"#quick-add-template-{POLISH}-button").GetAttribute("aria-label")));
    }

    [Fact]
    public void A_reader_who_may_not_change_the_project_is_not_offered_to_add_a_task()
    {
        UseLanguage("en");

        Assert.Empty(ShowWith(LAUNCH with { CanEdit = false }).FindAll("#add-task"));
    }

    [Fact]
    public void Each_task_has_a_pointer_that_scrolls_the_chart_to_its_bar()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        page.Find(".timeline-row:has(#timeline-task-20) > .timeline-away").Click();

        Assert.Contains("Sketch the hero", page.Find(".timeline-row:has(#timeline-task-20) > .timeline-away").TextContent);
        Assert.Contains(("timeline-scroll", 1380), Elements.ScrolledTo);
    }

    /// <summary>What the classes of a task's bar say of it, by name.</summary>
    private static IEnumerable<string> States(IRenderedComponent<ProjectPage> page, long taskId) =>
        page.Find($"#timeline-task-{taskId}").ClassList.Where(name => name.StartsWith("is-", StringComparison.Ordinal)).Order();

    private IRenderedComponent<ProjectPage> ShowTimeline()
    {
        Navigation.NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }

    private IRenderedComponent<ProjectPage> ShowWith(ProjectDetail detail)
    {
        DefaultServerAnswers.AnswerProject(Server, detail);
        return ShowTimeline();
    }
}
