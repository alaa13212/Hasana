using System.Globalization;
using AngleSharp.Dom;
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
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class CalendarScreenTests : DatedTasksContextBase
{
    private const long PROJECT = DefaultServerAnswers.LAUNCH;
    private const string CALENDAR = "#calendar";
    private const string FIRST_WEEK = "calendar-2026-11-29";
    private const string THIS_WEEK = "calendar-2026-12-06";
    private const string NEXT_WEEK = "calendar-2026-12-13";

    private static readonly SectionView DESIGN = new(null, null,
    [
        new TaskRow(LATE_TASK, "Review shots", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 7), IsLate: true),
        new TaskRow(SKETCH, "Sketch the hero", WorkStatus.InProgress, 0, MONA, StartDate: new DateOnly(2026, 12, 7), DueDate: new DateOnly(2026, 12, 15)),
        new TaskRow(UNDATED, "Someday", WorkStatus.ToDo, 0),
        new TaskRow(PAINT, "رسم الخلفية", WorkStatus.InReview, 0, StartDate: new DateOnly(2026, 12, 1), DueDate: new DateOnly(2026, 12, 7), IsPaused: true),
        new TaskRow(DONE_TASK, "Rig", WorkStatus.Done, 0, DueDate: new DateOnly(2026, 12, 2)),
        new TaskRow(BETA, "Beta", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 20), IsMilestone: true),
        new TaskRow(KICK_OFF, "Kick-off", WorkStatus.Done, 0, DueDate: new DateOnly(2026, 12, 3), IsMilestone: true),
        new TaskRow(SIGN_OFF, "Sign-off", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 4), IsLate: true, IsMilestone: true),
    ]);

    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Dates = new ProjectDates(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 3), IsLate: true),
        Sections = [DESIGN],
        Dependencies = new ProjectDependencies { Lines = [new DependencyLine(LATE_TASK, SKETCH, DependencyType.FinishToStart, IsInConflict: true)] },
    };

    public CalendarScreenTests()
    {
        DefaultServerAnswers.AnswerProject(Server, LAUNCH);
    }

    [Theory]
    [InlineData("en", ProjectKind.Delivery, "Calendar", "December 2026")]
    [InlineData("ar", ProjectKind.Backlog, "تقويم", "ديسمبر 2026")]
    public void Both_kinds_of_project_have_a_Calendar_of_the_month_whose_weeks_start_as_the_work_week_does(string code, ProjectKind kind, string tab, string month)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Kind = kind });

        IRenderedComponent<ProjectPage> page = ShowCalendar();

        Assert.Equal(tab, page.Find("#view-calendar[aria-selected=true]").TextContent.Trim());
        Assert.Equal(month, page.Find("#calendar-heading").TextContent);
        Assert.Equal([FIRST_WEEK, THIS_WEEK, NEXT_WEEK, "calendar-2026-12-20", "calendar-2026-12-27"], page.FindAll($"{CALENDAR} section").Select(week => week.Id));
        Assert.Equal(CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(DayOfWeek.Sunday), page.Find(".calendar-names > :first-child").TextContent);
        Assert.Equal(["--day: 5", "--day: 6"], page.FindAll($"#{THIS_WEEK} .calendar-cell.is-off").Select(cell => cell.GetAttribute("style")));
        Assert.Equal("8", page.Find($"{CALENDAR} [aria-current=date] .calendar-number").TextContent);
        Assert.Empty(page.FindAll($"{CALENDAR} [dir=ltr]:not(bdi), #calendar-phone [dir=ltr]:not(bdi)"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_task_with_a_start_date_is_a_bar_that_goes_on_in_the_next_row_and_one_without_is_on_its_Due_date()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowCalendar();

        Assert.Equal("--day: 1; --days: 6; --lane: 0", PlaceOf(page, $"{THIS_WEEK}-task-{SKETCH}"));
        Assert.Equal("--day: 0; --days: 3; --lane: 0", PlaceOf(page, $"{NEXT_WEEK}-task-{SKETCH}"));
        Assert.Equal(["is-bar", "is-going-on"], States(page, $"{THIS_WEEK}-task-{SKETCH}"));
        Assert.Equal(["is-bar", "has-begun"], States(page, $"{NEXT_WEEK}-task-{SKETCH}"));
        Assert.Equal("--day: 1; --days: 1; --lane: 2", PlaceOf(page, $"{THIS_WEEK}-task-{LATE_TASK}"));
        Assert.Equal(["is-late"], States(page, $"{THIS_WEEK}-task-{LATE_TASK}"));
        Assert.DoesNotContain("Someday", page.Find(CALENDAR).TextContent);
    }

    [Theory]
    [InlineData("en", "Due date paused", "Late", "Milestone", "Its dates break a dependency on a task it waits on")]
    [InlineData("ar", "تاريخ الاستحقاق متوقف مؤقتًا", "متأخرة", "معلم", "تواريخها تخالف اعتمادها على مهمة تنتظرها")]
    public void Milestones_paused_late_and_completed_tasks_and_broken_dependencies_are_told_apart(string code, string paused, string late, string milestone, string broken)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowCalendar();

        Assert.Equal(["is-milestone"], States(page, $"calendar-2026-12-20-task-{BETA}"));
        Assert.Equal(["is-milestone", "is-reached"], States(page, $"{FIRST_WEEK}-task-{KICK_OFF}"));
        Assert.Equal(["is-milestone", "is-late"], States(page, $"{FIRST_WEEK}-task-{SIGN_OFF}"));
        Assert.Contains(milestone, TaskIn(page, $"{FIRST_WEEK}-task-{KICK_OFF}").TextContent);
        Assert.Equal(["is-paused", "is-bar", "is-going-on"], States(page, $"{FIRST_WEEK}-task-{PAINT}"));
        Assert.Equal(paused, TaskIn(page, $"{FIRST_WEEK}-task-{PAINT}").QuerySelector(".timeline-pause")!.GetAttribute("title"));
        Assert.Contains(late, TaskIn(page, $"{THIS_WEEK}-task-{LATE_TASK}").TextContent);
        Assert.Equal(["is-completed"], States(page, $"{FIRST_WEEK}-task-{DONE_TASK}"));
        Assert.Equal([$"{THIS_WEEK}-task-20", $"{NEXT_WEEK}-task-20"], page.FindAll($"{CALENDAR} .calendar-conflict").Select(flag => flag.Closest("button")!.Id));
        Assert.Equal(broken, page.Find(".calendar-conflict").GetAttribute("title"));
        Assert.Empty(page.FindAll("svg path[marker-end], .timeline-link"));
    }

    [Theory]
    [InlineData("en", "Start date", "Target finish")]
    [InlineData("ar", "تاريخ البدء", "موعد الانتهاء المستهدف")]
    public void The_projects_start_date_and_Target_finish_are_flags_on_their_days(string code, string start, string finish)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowCalendar();

        IElement[] flags = [.. page.FindAll($"{CALENDAR} .calendar-flag")];
        Assert.Equal([(start, "--day: 2"), (finish, "--day: 0")], flags.Select(flag => (flag.TextContent.Trim(), flag.Closest(".calendar-date")!.GetAttribute("style"))));
        Assert.Equal([false, true], flags.Select(flag => flag.ClassList.Contains("is-late")));
    }

    [Theory]
    [InlineData("en", "3 more")]
    [InlineData("ar", "3 مهام أخرى")]
    public void A_full_day_says_how_many_more_it_has_and_opens_its_whole_list_long_bars_first(string code, string more)
    {
        UseLanguage(code);
        DateOnly day = new(2026, 12, 9);
        TaskRow[] tasks =
        [
            .. Enumerable.Range(40, 6).Select(id => new TaskRow(id, $"Task {id}", WorkStatus.ToDo, 0, DueDate: day)),
            new TaskRow(46, "Long", WorkStatus.ToDo, 0, StartDate: day.AddDays(-1), DueDate: day),
        ];
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [new SectionView(null, null, tasks)] });
        IRenderedComponent<ProjectPage> page = ShowCalendar();

        Assert.Equal(["Long", "Task 40", "Task 41", "Task 42"], page.FindAll($"{CALENDAR} .timeline-task-name").Select(name => name.TextContent.Trim()));
        IElement button = Assert.Single(page.FindAll(".calendar-more"));
        Assert.Equal(more, button.FirstChild!.TextContent.Trim());
        Assert.Equal("show-modal", button.GetAttribute("command"));
        button.Click();

        IElement list = page.Find($"dialog#{button.GetAttribute("commandfor")}");
        Assert.Contains(day.ToString("dddd d MMMM", CultureInfo.CurrentCulture), list.QuerySelector("h2")!.TextContent);
        Assert.Equal(["Long", .. Enumerable.Range(40, 6).Select(id => $"Task {id}")], list.QuerySelectorAll(".timeline-task-name").Select(name => name.TextContent.Trim()));
        Assert.Equal("close", list.QuerySelector("#calendar-list-task-45")!.GetAttribute("command"));
        page.Find("#calendar-list-task-45").Click();
        Assert.Single(page.FindAll("#task-pane-heading"));
    }

    [Fact]
    public void Previous_next_Today_and_the_week_move_the_calendar_and_the_address_holds_the_dates_shown_without_reading_again()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowCalendar();
        Assert.Contains("day=2026-12-08", Navigation.Uri);
        int loads = ProjectLoads().Count;

        page.Find("[aria-label='Next month']").Click();
        Assert.Equal("January 2027", page.Find("#calendar-heading").TextContent);
        Assert.Contains("day=2027-01-01", Navigation.Uri);
        page.Find("[aria-label='Previous month']").Click();
        Assert.Contains("day=2026-12-08", Navigation.Uri);

        page.Find("#calendar-span-Week").Change(true);
        Assert.Contains("span=week", Navigation.Uri);
        Assert.Equal([THIS_WEEK], page.FindAll($"{CALENDAR} section").Select(week => week.Id));
        Assert.Equal("6 Dec – 12 Dec", page.Find("#calendar-heading").TextContent);
        page.Find("[aria-label='Next week']").Click();
        page.Find("[aria-label='Next week']").Click();
        Assert.Contains("day=2026-12-22", Navigation.Uri);
        page.Find("#calendar-today").Click();

        Assert.Contains("day=2026-12-08", Navigation.Uri);
        Assert.Contains("span=week", Navigation.Uri);
        Assert.Equal(loads, ProjectLoads().Count);
    }

    [Theory]
    [InlineData("&day=2027-02-10", "February 2027")]
    [InlineData("&day=2027-02-10&span=week", "7 Feb – 13 Feb")]
    [InlineData("&day=nonsense&span=year", "December 2026")]
    [InlineData("&day=0001-01-01", "March 0001")]
    [InlineData("&day=9999-12-31", "October 9999")]
    public void A_link_opens_the_dates_it_holds_and_one_with_none_or_past_the_calendars_ends_still_opens(string query, string heading)
    {
        UseLanguage("en");

        Assert.Equal(heading, ShowCalendar(query).Find("#calendar-heading").TextContent);
    }

    [Theory]
    [InlineData(ProjectKind.Delivery, TaskFilter.All)]
    [InlineData(ProjectKind.Backlog, TaskFilter.Incomplete)]
    public void Show_offers_all_or_the_incomplete_tasks_and_a_Backlogs_choice_leaves_its_List_as_it_was(ProjectKind kind, TaskFilter own)
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            query => LAUNCH with { Kind = kind, Filter = query.Filter ?? (query.IsCalendar ? own : Project.DefaultFilterOf(kind)) });
        IRenderedComponent<ProjectPage> page = ShowCalendar("&sort=DueDate");
        ProjectQuery first = ProjectLoads()[^1];
        Assert.Equal((true, null, TaskSort.Position, true), (first.IsCalendar, first.Filter, first.Sort, first.ShouldReadDependencies));

        page.Find("#filter-menu").Click();
        Assert.Equal(["All tasks", "Incomplete tasks"], page.FindAll("#task-filter input").Select(choice => choice.GetAttribute("aria-label")));
        Assert.Empty(page.FindAll("#group-done, #completion-window, #sort-menu"));
        TaskFilter other = own == TaskFilter.All ? TaskFilter.Incomplete : TaskFilter.All;
        page.Find($"#task-filter-{other}").Change(true);
        Assert.Equal(other, ProjectLoads()[^1].Filter);
        page.Find($"#task-filter-{own}").Change(true);
        Assert.Null(ProjectLoads()[^1].Filter);

        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?sort=DueDate");

        ProjectQuery list = ProjectLoads()[^1];
        Assert.Equal((false, null, TaskSort.DueDate), (list.IsCalendar, list.Filter, list.Sort));
    }

    [Fact]
    public void The_views_filter_applies()
    {
        UseLanguage("en");
        string late = FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))!;

        ShowCalendar($"&filter={Uri.EscapeDataString(late)}");

        Assert.Equal(late, FilterAddress.Write(ProjectLoads()[^1].Where));
    }

    [Fact]
    public void A_Named_view_of_a_week_opens_on_today_and_another_date_is_no_change_to_it_while_a_month_is()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default), new FoundView(new SavedViewSummary(VIEW, "This week", false,
            new SavedViewSettings { Layout = ViewLayout.Calendar, CalendarSpan = CalendarSpan.Week })));
        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?named={VIEW}&day=2025-01-01");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("6 Dec – 12 Dec", page.Find("#calendar-heading").TextContent);
        page.WaitForAssertion(() => Assert.Contains("day=2026-12-08", Navigation.Uri));
        page.Find("[aria-label='Next week']").Click();
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-view"));
        page.Find("#calendar-span-Month").Change(true);
        page.Find("#reset-view").Click();

        Assert.Equal("6 Dec – 12 Dec", page.Find("#calendar-heading").TextContent);
        Assert.EndsWith("span=week", page.Find("#view-calendar").GetAttribute("href")!.Split("&named")[0]);
    }

    [Fact]
    public void Whoever_may_save_the_default_keeps_the_Calendar_with_its_week()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(null, true));
        Server.Answer<ISavedViewService>(service => service.SaveDefaultAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowCalendar("&span=week");

        OpenViewMenu(page);
        page.Find("#save-default").Click();

        SavedViewSettings saved = Assert.Single(Server.Sent<ISavedViewService, SaveDefaultForm>(service => service.SaveDefaultAsync(default!, default))).Settings;
        Assert.Equal((ViewLayout.Calendar, CalendarSpan.Week, null), (saved.Layout, saved.CalendarSpan, saved.CompletionFilter));
    }

    [Theory]
    [InlineData("en", "Monday 7 December, 3 tasks", "Tuesday 8 December, 1 task", "Sunday 13 December, 1 task")]
    [InlineData("ar", "الاثنين 7 ديسمبر، 3 مهام", "الثلاثاء 8 ديسمبر، مهمة واحدة", "الأحد 13 ديسمبر، مهمة واحدة")]
    public void On_a_phone_a_small_month_with_dots_stands_over_the_chosen_days_tasks_the_undated_last(string code, params string[] labels)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowCalendar();

        Assert.Equal(35, page.FindAll("#calendar-phone .calendar-day").Count);
        Assert.Equal(labels, new[] { 7, 8, 13 }.Select(day => page.Find($"#calendar-day-2026-12-{day:00}").GetAttribute("aria-label")));
        Assert.Equal((1, 0), (page.FindAll("#calendar-day-2026-12-08 .calendar-dot").Count, page.FindAll("#calendar-day-2026-12-17 .calendar-dot").Count));
        Assert.Equal(["Sketch the hero"], Names(page, "calendar-chosen"));

        page.Find("#calendar-day-2026-12-07").Click();

        Assert.Equal(["Sketch the hero", "رسم الخلفية", "Review shots"], Names(page, "calendar-chosen"));
        Assert.Equal("true", page.Find("#calendar-day-2026-12-07").GetAttribute("aria-pressed"));
        Assert.Equal(["Someday"], Names(page, "calendar-undated"));
        Assert.Equal("calendar-undated", page.Find(".calendar-list").LastElementChild!.Id);
        Assert.Empty(page.FindAll("#calendar-phone :is([draggable], [data-drag-id], input, .check-circle, .agenda-track)"));
        page.Find("#calendar-chosen-task-23").Click();
        Assert.Single(page.FindAll("#task-pane-heading"));
    }

    [Theory]
    [InlineData("en", "No tasks on this day.")]
    [InlineData("ar", "لا توجد مهام في هذا اليوم.")]
    public void On_a_phone_a_day_with_no_tasks_says_so_and_names_the_projects_date(string code, string empty)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [] });

        IRenderedComponent<ProjectPage> page = ShowCalendar("&day=2026-12-06&span=week");

        Assert.Equal(7, page.FindAll("#calendar-phone .calendar-day").Count);
        Assert.Equal(empty, page.Find("#calendar-day-empty").TextContent.Trim());
        Assert.Single(page.FindAll(".calendar-list-flags .calendar-flag.is-late"));
        Assert.Single(page.FindAll("#calendar-day-2026-12-06 .calendar-dot.is-flag"));
    }

    [Fact]
    public async Task A_live_update_moves_a_task_and_keeps_the_dates_shown()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowCalendar("&day=2027-01-20");
        Assert.Empty(page.FindAll($"{CALENDAR} .calendar-task"));

        TaskRow moved = new(LATE_TASK, "Review shots", WorkStatus.ToDo, 0, DueDate: new DateOnly(2027, 1, 21));
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [new SectionView(null, null, [moved])] });
        await page.InvokeAsync(() => Feed.RaiseAsync(new LiveItem(LiveItemKind.Project, PROJECT)));

        page.WaitForAssertion(() => Assert.Equal("--day: 4; --days: 1; --lane: 0", PlaceOf(page, $"calendar-2027-01-17-task-{LATE_TASK}")));
        Assert.Equal("January 2027", page.Find("#calendar-heading").TextContent);
    }

    [Fact]
    public void A_tasks_check_completes_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowCalendar();

        page.Find($"#{THIS_WEEK}-check-23").Click();

        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((LATE_TASK, WorkStatus.Done), (sent.TaskId, sent.Status));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData(" .timeline-task-name", 1)]
    public void A_task_opens_and_its_name_opens_it_with_the_name_selected(string target, int selections)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowCalendar();

        page.Find($"#{THIS_WEEK}-task-21{target}").Click();

        Assert.Single(page.FindAll("#task-pane-heading"));
        Assert.Equal(selections, Elements.Selections);
        Assert.Equal("true", page.Find($"#{THIS_WEEK}-task-21").GetAttribute("aria-current"));
    }

    /// <summary>The names of the tasks a phone lists for the chosen day, or among the undated ones, in order.</summary>
    private static IEnumerable<string> Names(IRenderedComponent<ProjectPage> page, string sectionId) =>
        page.FindAll($"#{sectionId} .timeline-task-name").Select(name => name.TextContent.Trim());

    private static IElement TaskIn(IRenderedComponent<ProjectPage> page, string taskId) => page.Find($"#{taskId}").Closest(".calendar-task")!;

    private static string? PlaceOf(IRenderedComponent<ProjectPage> page, string taskId) => TaskIn(page, taskId).Closest("li")!.GetAttribute("style");

    /// <summary>The classes that draw a task's state and its ends in a week.</summary>
    private static IEnumerable<string> States(IRenderedComponent<ProjectPage> page, string taskId) =>
        TaskIn(page, taskId).ClassList.Where(name => name.StartsWith("is-", StringComparison.Ordinal) || name.StartsWith("has-", StringComparison.Ordinal));

    private IRenderedComponent<ProjectPage> ShowCalendar(string query = "")
    {
        Navigation.NavigateTo(ProjectLink.CalendarPathOf(PROJECT) + query);
        return Show();
    }
}
