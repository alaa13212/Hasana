using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class CalendarScreenTests : DatedTasksContextBase
{
    private const long PROJECT = DefaultServerAnswers.LAUNCH;
    private const string CALENDAR = "#calendar";
    private const string LIST = "dialog#calendar-day-list";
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
    [InlineData("en", "Needs reassignment", "Pushed once", "Shifted 2 times")]
    [InlineData("ar", "بحاجة إلى إعادة إسناد", "أُجِّل مرة واحدة", "أُزيح مرتين")]
    public void In_a_month_reassignment_and_pushes_are_icons_named_by_their_tooltips_and_in_a_week_they_are_words(string code, string reassign, string pushed, string shifted)
    {
        UseLanguage(code);
        TaskRow row = new(40, "Ink the hero", WorkStatus.ToDo, 0, MONA, IsToReassign: true, DueDate: new DateOnly(2026, 12, 9), PushCount: 1, ShiftPushCount: 2);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [new SectionView(null, null, [row])] });

        IRenderedComponent<ProjectPage> page = ShowCalendar();

        string badges = $"#{THIS_WEEK}-task-40 .badge";
        Assert.Equal([reassign, pushed, shifted], page.FindAll(badges).Select(badge => badge.GetAttribute("title")));
        Assert.Equal([reassign, pushed, shifted], page.FindAll($"{badges} > .sr-only").Select(words => words.TextContent));
        Assert.All(page.FindAll(badges), badge => Assert.Single(badge.QuerySelectorAll("svg")));
        page.Find("#calendar-span-Week").Change(true);
        Assert.Equal([reassign, pushed, shifted], page.FindAll(badges).Select(badge => badge.TextContent.Trim()));
        Assert.Empty(page.FindAll($"{badges} svg"));
    }

    [Fact]
    public void The_week_of_today_is_brought_in_sight_as_its_month_opens_and_on_Today()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowCalendar();
        Assert.Equal([THIS_WEEK], Elements.Shown);

        page.Find("[aria-label='Next month']").Click();
        Assert.Equal([THIS_WEEK], Elements.Shown);
        page.Find("#calendar-today").Click();
        Assert.Equal([THIS_WEEK, THIS_WEEK], Elements.Shown);
        page.Find("#calendar-today").Click();

        Assert.Equal([THIS_WEEK, THIS_WEEK, THIS_WEEK], Elements.Shown);
    }

    [Theory]
    [InlineData("&day=2026-11-10")]
    [InlineData("&day=2026-12-08&span=week")]
    public void Another_month_or_a_week_opens_where_it_starts(string query)
    {
        UseLanguage("en");

        ShowCalendar(query);

        Assert.Empty(Elements.Shown);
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
        Assert.Equal("6 – 12 Dec", page.Find("#calendar-heading").TextContent);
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
    [InlineData("&day=2027-02-10&span=week", "7 – 13 Feb")]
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
            query => LAUNCH with { Kind = kind, Filter = query.Filter ?? Project.DefaultFilterOf(kind, query.Layout) });
        IRenderedComponent<ProjectPage> page = ShowCalendar("&sort=DueDate");
        ProjectQuery first = ProjectLoads()[^1];
        Assert.Equal((ViewLayout.Calendar, null, TaskSort.Position, true), (first.Layout, first.Filter, first.Sort, first.ShouldReadDependencies));

        page.Find("#display-button").Click();
        Assert.Equal(["All tasks", "Incomplete tasks"], page.FindAll("#task-filter input").Select(choice => choice.GetAttribute("aria-label")));
        Assert.Empty(page.FindAll("#group-done, #completion-window, [id^=task-sort-]"));
        TaskFilter other = own == TaskFilter.All ? TaskFilter.Incomplete : TaskFilter.All;
        page.Find($"#task-filter-{other}").Change(true);
        Assert.Equal(other, ProjectLoads()[^1].Filter);
        Assert.Contains($"show={other}", Navigation.Uri);
        Assert.Contains($"show={other}", page.Find("#view-calendar").GetAttribute("href"));
        page.Find($"#task-filter-{own}").Change(true);
        Assert.DoesNotContain("show=", Navigation.Uri);
        Assert.Null(ProjectLoads()[^1].Filter);

        Navigation.NavigateTo($"{ProjectLink.PathOf(PROJECT)}?sort=DueDate");

        ProjectQuery list = ProjectLoads()[^1];
        Assert.Equal((ViewLayout.List, null, TaskSort.DueDate), (list.Layout, list.Filter, list.Sort));
    }

    [Fact]
    public void A_link_opens_with_the_tasks_it_shows()
    {
        UseLanguage("en");

        ShowCalendar("&day=2026-12-22&show=Incomplete");

        Assert.Equal(TaskFilter.Incomplete, ProjectLoads()[^1].Filter);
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

        Assert.Equal("6 – 12 Dec", page.Find("#calendar-heading").TextContent);
        page.WaitForAssertion(() => Assert.Contains("day=2026-12-08", Navigation.Uri));
        page.Find("[aria-label='Next week']").Click();
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-view"));
        page.Find("#calendar-span-Month").Change(true);
        page.Find("#reset-view").Click();

        Assert.Equal("6 – 12 Dec", page.Find("#calendar-heading").TextContent);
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
    [InlineData("en", "No tasks on this day.", "Sunday 6 December, no tasks, Start date, Target finish", "Start date 6 Dec", "Target finish 6 Dec")]
    [InlineData("ar", "لا توجد مهام في هذا اليوم.", "الأحد 6 ديسمبر، بلا مهام، تاريخ البدء، موعد الانتهاء المستهدف", "تاريخ البدء 6 ديسمبر", "موعد الانتهاء المستهدف 6 ديسمبر")]
    public void On_a_phone_a_day_with_no_tasks_says_so_and_the_projects_dates_are_named(string code, string empty, string label, params string[] key)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [], Dates = LAUNCH.Dates with { Start = new DateOnly(2026, 12, 6) } });

        IRenderedComponent<ProjectPage> page = ShowCalendar("&day=2026-12-06&span=week");

        Assert.Equal(7, page.FindAll("#calendar-phone .calendar-day").Count);
        Assert.Equal(empty, page.Find("#calendar-day-empty").TextContent.Trim());
        Assert.Equal(label, page.Find("#calendar-day-2026-12-06").GetAttribute("aria-label"));
        Assert.Equal(key, page.FindAll(".calendar-key > li").Select(item => item.TextContent.Trim()));
        Assert.Equal(2, page.FindAll("#calendar-day-2026-12-06 .calendar-dot.is-flag").Count);
        Assert.Single(page.FindAll(".calendar-key .is-late"));
    }

    [Theory]
    [InlineData("en", ProjectKind.Backlog, "", "Nothing here matches the filter.", "Thursday 17 December, no tasks match the filter")]
    [InlineData("ar", ProjectKind.Backlog, "", "لا شيء هنا يطابق عامل التصفية.", "الخميس 17 ديسمبر، لا مهام تطابق عامل التصفية")]
    [InlineData("en", ProjectKind.Delivery, "late", "Nothing here matches the filter.", "Thursday 17 December, no tasks match the filter")]
    [InlineData("en", ProjectKind.Delivery, "", "No tasks on this day.", "Thursday 17 December, no tasks")]
    public void On_a_phone_a_day_whose_tasks_may_be_hidden_says_so(string code, ProjectKind kind, string filter, string empty, string label)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Kind = kind, Filter = Project.DefaultFilterOf(kind, ViewLayout.Calendar) });
        string where = filter == "late" ? $"&filter={Uri.EscapeDataString(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))!)}" : string.Empty;

        IRenderedComponent<ProjectPage> page = ShowCalendar($"&day=2026-12-17{where}");

        Assert.Equal(empty, page.Find("#calendar-day-empty").TextContent.Trim());
        Assert.Equal(label, page.Find("#calendar-day-2026-12-17").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("en", "Subtask of Hero")]
    [InlineData("ar", "مهمة فرعية من Hero")]
    public void A_subtask_names_its_parent_in_the_month_the_week_the_list_of_a_day_and_on_a_phone(string code, string parent)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, FullDay() with { ParentNames = new Dictionary<long, string> { [40] = "Hero" } });
        IRenderedComponent<ProjectPage> page = ShowCalendar("&day=2026-12-09");
        Assert.True(ProjectLoads()[^1].ShouldReadParentNames);
        page.Find(".calendar-more").Click();

        Assert.Equal(parent, Assert.Single(page.FindAll($"{CALENDAR} .calendar-parent")).TextContent);
        Assert.Contains("Hero", page.Find($"#{THIS_WEEK}-task-40").GetAttribute("title"));
        Assert.Equal(parent, Assert.Single(page.FindAll(".calendar-day-list .calendar-parent")).TextContent);
        Assert.Equal(parent, Assert.Single(page.FindAll("#calendar-phone .agenda-parent")).TextContent);
        page.Find("#calendar-span-Week").Change(true);
        Assert.Equal(parent, Assert.Single(page.FindAll($"{CALENDAR} .calendar-parent")).TextContent);
    }

    [Theory]
    [InlineData("en", "Complete anyway", "Marked complete")]
    [InlineData("ar", "أكمل على أي حال", "حُدّدت المهمة كمكتملة")]
    public void What_a_check_in_the_list_of_a_day_asks_and_offers_stands_in_the_list(string code, string anyway, string completed)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, FullDay());
        Server.Answer<ITaskService, TaskStatusForm, StatusChangeResult>(service => service.SetStatusAsync(default!, default),
            form => new StatusChangeResult { UndoToken = Guid.NewGuid(), Status = form.Status });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowCalendar();
        page.Find(".calendar-more").Click();

        page.Find("#calendar-list-check-45").Click();
        Assert.Equal(anyway, Assert.Single(page.FindAll("#status-anyway")).TextContent.Trim());
        page.Find($"{LIST} #status-anyway").Click();

        page.WaitForAssertion(() => Assert.Contains(completed, page.Find($"{LIST} #undo-message").TextContent));
        Assert.Empty(message.FindAll("#undo-message"));
        Assert.Empty(page.FindAll("#status-anyway"));
        page.Find(LIST).TriggerEvent("onclose", EventArgs.Empty);
        message.WaitForAssertion(() => Assert.Single(message.FindAll("#undo-message")));
        Assert.Empty(page.FindAll("#undo-message"));
        message.Find("#undo-button").Click();
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
    }

    [Fact]
    public void A_refused_check_in_the_list_of_a_day_says_so_there_and_a_question_left_open_goes_with_the_list()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, FullDay());
        Server.Fault<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default), new RefusedException(Refusal.UnknownTask));
        IRenderedComponent<ProjectPage> page = ShowCalendar();
        page.Find(".calendar-more").Click();

        page.Find("#calendar-list-check-44").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll($"{LIST} .alert-error")));
        Assert.Single(page.FindAll(".alert-error"));
        page.Find("#calendar-list-check-45").Click();
        Assert.Single(page.FindAll($"{LIST} #task-status-warning"));
        page.Find(LIST).TriggerEvent("onclose", EventArgs.Empty);

        Assert.Empty(page.FindAll("#task-status-warning"));
        Navigation.NavigateTo(ProjectLink.PathOf(PROJECT));
        page.Find("#task-45 .check-circle").Click();
        Assert.Single(page.FindAll("#task-status-warning"));
    }

    [Fact]
    public async Task A_live_change_shows_in_the_open_list_of_a_day()
    {
        UseLanguage("en");
        ProjectDetail full = FullDay();
        DefaultServerAnswers.AnswerProject(Server, full);
        IRenderedComponent<ProjectPage> page = ShowCalendar();
        page.Find(".calendar-more").Click();

        await ShowLiveAsync(full with { Sections = [new SectionView(null, null, full.Sections[0].Tasks.Take(1).ToList())] });
        page.WaitForAssertion(() => Assert.Equal("Task 40", Assert.Single(page.FindAll($"{LIST} .timeline-task-name")).TextContent.Trim()));
        Assert.Empty(page.FindAll(".calendar-more"));

        await ShowLiveAsync(full with { Sections = [], Filter = TaskFilter.Incomplete });
        page.WaitForAssertion(() => Assert.Equal("Nothing here matches the filter.", page.Find($"{LIST} .empty-line").TextContent.Trim()));
        Assert.Contains("9 December", page.Find($"{LIST} h2").TextContent);

        Task ShowLiveAsync(ProjectDetail detail)
        {
            DefaultServerAnswers.AnswerProject(Server, detail);
            return page.InvokeAsync(() => Feed.RaiseAsync(new LiveItem(LiveItemKind.Project, PROJECT)));
        }
    }

    [Fact]
    public void The_weeks_of_a_work_week_from_Monday_start_on_Monday()
    {
        UseLanguage("en");
        DayOfWeek[] weekdays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        Server.Answer<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default), new CalendarSettings(weekdays, "Europe/Berlin"));

        IRenderedComponent<ProjectPage> page = ShowCalendar();

        Assert.Equal(["calendar-2026-11-30", "calendar-2026-12-07", "calendar-2026-12-14", "calendar-2026-12-21", "calendar-2026-12-28"], page.FindAll($"{CALENDAR} section").Select(week => week.Id));
        Assert.Equal("Monday", page.Find(".calendar-names > :first-child").TextContent);
        Assert.Equal(["--day: 5", "--day: 6"], page.FindAll("#calendar-2026-12-07 .calendar-cell.is-off").Select(cell => cell.GetAttribute("style")));
        Assert.Equal("--day: 0; --days: 7; --lane: 0", PlaceOf(page, $"calendar-2026-12-07-task-{SKETCH}"));
        page.Find("#calendar-span-Week").Change(true);
        Assert.Equal("7 – 13 Dec", page.Find("#calendar-heading").TextContent);
    }

    [Fact]
    public void Subtasks_expanded_on_the_Timeline_stay_off_the_Calendar()
    {
        UseLanguage("en");
        TaskRow ink = new(41, "Ink", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 9));
        Server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            query => LAUNCH with { Parents = query.ShouldReadSubtasks ? [new ParentTask(SKETCH, 1, true, [ink])] : [] });
        Navigation.NavigateTo(ProjectLink.TimelinePathOf(PROJECT));
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Single(page.FindAll("#timeline-task-41"));

        Navigation.NavigateTo(ProjectLink.CalendarPathOf(PROJECT));

        page.WaitForAssertion(() => Assert.Single(page.FindAll($"#{THIS_WEEK}-task-{SKETCH}")));
        Assert.DoesNotContain("Ink", page.Find(".calendar").TextContent + page.Find("#calendar-phone").TextContent);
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
    [InlineData("")]
    [InlineData(" .timeline-task-name")]
    public void A_task_and_its_name_open_it_without_selecting_the_name(string target)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowCalendar();

        page.Find($"#{THIS_WEEK}-task-21{target}").Click();

        Assert.Single(page.FindAll("#task-pane-heading"));
        Assert.Equal(0, Elements.Selections);
        Assert.Equal("true", page.Find($"#{THIS_WEEK}-task-21").GetAttribute("aria-current"));
    }

    /// <summary>The project with six tasks due on Wednesday 9 December, more than its day has room for, the last of which waits on another.</summary>
    private static ProjectDetail FullDay() => LAUNCH with
    {
        Sections = [new SectionView(null, null, Enumerable.Range(40, 6).Select(id => new TaskRow(id, $"Task {id}", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 9), OpenBlockingCount: id == 45 ? 1 : 0)).ToList())],
    };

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
