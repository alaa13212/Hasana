using System.Globalization;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class MyCalendarScreenTests : TaskCalendarContextBase
{
    private const long WALK = 24;
    private const string CALENDAR = $"{MyTasksPage.ROUTE}?view=calendar";
    private const string ADD_TENTH = "#calendar-add-2026-12-10";
    private const string FORM = "#calendar-own-form";

    private static readonly CalendarTaskView JUDGED = Shown(new TaskRow(WALK, "Judge the walk", WorkStatus.InReview, 0, DueDate: new DateOnly(2026, 12, 30)));

    private static readonly MyCalendar MINE = new(TASKS,
    [
        new OwedOnDay(JUDGED, new OwedOfKind(OwedKind.Review, 1, new DateOnly(2026, 12, 7)), IsLate: true),
        new OwedOnDay(JUDGED, new OwedOfKind(OwedKind.Decision, 2, TENTH), IsLate: false),
    ]);

    public MyCalendarScreenTests()
    {
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Server.Answer<ITaskCalendarService, MyCalendar>(service => service.GetMineAsync(default!, default), MINE);
        Server.Answer<ITaskCalendarService, IReadOnlyList<ProjectChoice>>(service => service.GetProjectsTakingOwnAsync(default), [new ProjectChoice(SPRING, "Spring release"), new ProjectChoice(72, "الحملة")]);
    }

    [Theory]
    [InlineData("en", "Calendar", "December 2026", "Subtask of Hero costume")]
    [InlineData("ar", "تقويم", "ديسمبر 2026", "مهمة فرعية من Hero costume")]
    public void My_Tasks_has_a_Calendar_whose_tasks_name_their_project_and_parent(string code, string tab, string month, string parent)
    {
        UseLanguage(code);

        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        Assert.Equal(tab, page.Find("#view-calendar[aria-selected=true]").TextContent.Trim());
        Assert.Equal(month, page.Find("#calendar-heading").TextContent);
        Assert.Equal(["Spring release", "الحملة", "Spring release"], page.FindAll($"#{THIS_WEEK} [data-calendar-task] .task-project-mark").Select(mark => mark.TextContent.Trim()));
        Assert.Equal(parent, page.Find($"#{THIS_WEEK}-task-{CAPE} .calendar-parent").TextContent.Trim());
        Assert.Empty(page.FindAll("#calendar .avatar-initials, .task-section, #my-board"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Review you owe", "2 decisions you owe")]
    [InlineData("ar", "مراجعة مطلوبة منك", "قراران مطلوبان منك")]
    public async Task What_the_reader_owes_stands_on_its_own_date_marked_and_never_drags_and_opens_the_task(string code, string review, string decisions)
    {
        UseLanguage(code);
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        Assert.Equal([review, decisions], page.FindAll("#calendar .is-owed .calendar-owed").Select(owed => owed.TextContent.Trim()));
        Assert.Equal(["--day: 1", "--day: 4"], page.FindAll("#calendar .is-owed").Select(owed => owed.Closest("li")!.GetAttribute("style")![..8]));
        Assert.Equal([true, false], page.FindAll("#calendar .is-owed").Select(owed => owed.ClassList.Contains("is-late")));
        Assert.Empty(page.FindAll("#calendar .is-owed .check-circle, #calendar .is-owed[data-calendar-task], #calendar .is-owed:not([data-timeline-fixed])"));

        await DragAsync(page, new CalendarDrag(WALK, TimelineDragStage.Dropped, NINTH.DayNumber, TENTH.DayNumber, new TimelinePoint(500, 300)));
        Assert.Empty(SentDates());

        await page.Find($"#{THIS_WEEK}-task-{WALK}-decision-2026-12-10").ClickAsync();
        Assert.Contains($"task={WALK}", Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Completed tasks shown because of the filter")]
    [InlineData("ar", "تظهر المهام المكتملة بسبب عامل التصفية")]
    public async Task A_filter_by_a_completed_status_says_so_and_keeps_Incomplete(string code, string shown)
    {
        UseLanguage(code);
        IRenderedComponent<MyTasksPage> page = ShowCalendar($"&filter={FILTER_DONE}");

        await AssertCompletedAskedAsync(page, shown);
        Assert.True(Asked()[^1].IsOpenOnly);
    }

    [Fact]
    public async Task A_task_drags_wherever_the_reader_may_change_its_date_and_Unscheduled_gives_one()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = ShowCalendar();
        Assert.Equal(["20", "21"], Draggable(page).Order());

        await DragAsync(page, Drop(CAPE, TENTH));
        await page.Find("#calendar-unscheduled-toggle").ClickAsync();
        Assert.Equal(["Someday"], Names(page, "#calendar-unscheduled"));
        await DragAsync(page, Drop(SOMEDAY, TENTH));

        Assert.Equal([(CAPE, TENTH), (SOMEDAY, TENTH)], SentDates().Select(form => (form.TaskId, form.Due!.Date!.Value)));
    }

    [Theory]
    [InlineData("en", "Choose a project", "Choose the project the task goes in.")]
    [InlineData("ar", "اختر مشروعًا", "اختر المشروع الذي توضع فيه المهمة.")]
    public async Task The_plus_on_a_day_asks_for_a_name_and_a_project_and_adds_the_readers_own_task_due_then(string code, string choose, string missing)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, long>(service => service.QuickAddAsync(default!, default), 50);
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        await page.Find(ADD_TENTH).ClickAsync();
        Assert.Equal("calendar-own-name", Elements.Focused[^1]);
        Assert.Contains(choose, page.Find("#calendar-own-project").TextContent);
        await page.Find("#calendar-own-name").ChangeAsync("Ink the hero");
        await page.Find(FORM).SubmitAsync();
        Assert.Contains(missing, page.Find(FORM).TextContent);
        Assert.Empty(Added());

        await page.Find("#calendar-own-project").ClickAsync();
        Assert.Equal(2, page.FindAll("#calendar-own-project-menu [role=option]").Count);
        await page.FindAll("#calendar-own-project-menu [role=option] button")[0].ClickAsync();
        await page.Find(FORM).SubmitAsync();

        QuickAddForm form = Assert.Single(Added());
        Assert.Equal((SPRING, "Ink the hero", TENTH), (form.ProjectId, form.Name, form.OwnDueDate));
        Assert.Empty(page.FindAll(FORM));

        await page.Find(ADD_TENTH).ClickAsync();
        Assert.Contains("Spring release", page.Find("#calendar-own-project").TextContent);
        await page.Find("#calendar-own-name").KeyDownAsync("Escape");
        Assert.Empty(page.FindAll(FORM));
    }

    [Fact]
    public async Task The_only_project_there_is_needs_no_picking()
    {
        UseLanguage("en");
        Server.Answer<ITaskCalendarService, IReadOnlyList<ProjectChoice>>(service => service.GetProjectsTakingOwnAsync(default), [new ProjectChoice(SPRING, "Spring release")]);
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        await page.Find(ADD_TENTH).ClickAsync();

        Assert.Contains("Spring release", page.Find("#calendar-own-project").TextContent);
    }

    [Theory]
    [InlineData("en", "There is no project you can add tasks to.")]
    [InlineData("ar", "لا يوجد مشروع يمكنك إضافة مهام إليه.")]
    public async Task Without_a_project_to_add_to_the_card_says_what_to_do_next(string code, string none)
    {
        UseLanguage(code);
        AnswerTakingNone();
        DefaultServerAnswers.AnswerRights(Server, _ => TeamRights.NONE);
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        await page.Find(ADD_TENTH).ClickAsync();

        Assert.Contains(none, page.Find($"{FORM} #calendar-no-project-help").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(page.FindAll($"{FORM} #calendar-no-project-note"));
        Assert.Empty(page.FindAll("#calendar-no-project-task"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No project takes a task of your own.")]
    [InlineData("ar", "لا يوجد مشروع يقبل مهمة خاصة بك.")]
    public async Task Someone_whose_projects_take_no_task_of_their_own_is_led_to_the_pane_of_a_new_task(string code, string none)
    {
        UseLanguage(code);
        AnswerTakingNone();
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(null, TeamRight.Dispatch | TeamRight.WorkOnProjects));
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        await page.Find(ADD_TENTH).ClickAsync();
        Assert.Contains(none, page.Find("#calendar-no-project-help").TextContent, StringComparison.Ordinal);
        await page.Find("#calendar-own-name").ChangeAsync("Ink the hero");
        await page.Find("#calendar-no-project-task").ClickAsync();

        Assert.Equal("Ink the hero", page.WaitForElement("#new-task-name").GetAttribute("value"));
        Assert.Empty(page.FindAll(FORM));
    }

    [Fact]
    public async Task A_task_added_shows_on_its_day_before_the_server_answers_and_comes_back_to_the_card_when_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<long> adding = Server.Hold<ITaskService, long>(service => service.QuickAddAsync(default!, default));
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        await AddOnTenthAsync(page, "Ink the hero");

        Assert.Empty(page.FindAll(FORM));
        Assert.Contains("Spring release", Assert.Single(page.FindAll("#calendar .is-being-added")).TextContent);

        await page.InvokeAsync(() => adding.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed)));

        page.WaitForElement(FORM);
        Assert.Empty(page.FindAll("#calendar .is-being-added"));
        Assert.Equal("Ink the hero", page.Find("#calendar-own-name").GetAttribute("value"));
        Assert.Contains("Spring release", page.Find("#calendar-own-project").TextContent);
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("Ink the hero 11 Dec 2026", null, "2026-12-11")]
    [InlineData("Ink the hero @mona", 8L, "2026-12-10")]
    [InlineData("Ink the hero @mona 11 Dec 2026", 8L, "2026-12-11")]
    public async Task What_the_line_says_goes_before_the_day_and_the_reader(string line, long? assigneeId, string day)
    {
        UseLanguage("en");
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), new NewTaskReach([new PersonSummary(8, "Mona Al-Saud", string.Empty)], true));
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        await AddOnTenthAsync(page, line);

        QuickAddForm form = Assert.Single(Added());
        Assert.Equal(("Ink the hero", assigneeId, DateOnly.Parse(day, CultureInfo.InvariantCulture)), (form.Name, form.AssigneeId, form.OwnDueDate ?? form.DueDate));
        Assert.Equal(assigneeId is null, form.OwnDueDate is not null);
    }

    [Theory]
    [InlineData("en", "Incomplete tasks")]
    [InlineData("ar", "المهام غير المكتملة")]
    public async Task It_starts_on_Incomplete_and_reads_the_weeks_shown_through_the_Filter(string code, string incomplete)
    {
        UseLanguage(code);
        string late = FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))!;
        IRenderedComponent<MyTasksPage> page = ShowCalendar($"&filter={Uri.EscapeDataString(late)}");
        Assert.Contains(incomplete, page.Find("#show-tasks-button").TextContent);

        await page.Find("[data-calendar-turn='1'] button").ClickAsync();
        await page.Find("#show-tasks-button").ClickAsync();
        await page.Find("#task-filter-All").ChangeAsync(true);

        IReadOnlyList<CalendarQuery> asked = Asked();
        Assert.Equal((new DateOnly(2026, 11, 29), new DateOnly(2027, 1, 2), true), (asked[0].From, asked[0].To, asked[0].IsOpenOnly));
        Assert.Equal((new DateOnly(2026, 12, 27), false), (asked[^1].From, asked[^1].IsOpenOnly));
        Assert.All(asked, query => Assert.Equal(late, FilterAddress.Write(query.Where)));
        Assert.Empty(Server.Sent<IMyWorkService, MyTasksQuery>(service => service.GetMyTasksAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "", "Nothing here matches the filter.")]
    [InlineData("ar", "", "لا شيء هنا يطابق عامل التصفية.")]
    [InlineData("en", "&show=All", "No tasks on this day.")]
    public void An_empty_day_says_tasks_may_be_hidden_unless_all_are_shown(string code, string show, string empty)
    {
        UseLanguage(code);

        IRenderedComponent<MyTasksPage> page = ShowCalendar($"&day=2026-12-25{show}");

        Assert.Equal(empty, EmptyDayText(page));
    }

    [Fact]
    public async Task What_it_shows_stays_in_the_address_through_a_reload_an_open_task_and_the_other_tabs()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = ShowCalendar();
        await page.Find("#show-tasks-button").ClickAsync();
        await page.Find("#task-filter-All").ChangeAsync(true);
        Assert.Contains("show=All", Navigation.Uri);

        await page.Find($"#{THIS_WEEK}-task-{WALK}-decision-2026-12-10").ClickAsync();
        Assert.Contains("show=All", Navigation.Uri);
        Assert.Contains("show=All", page.Find("#view-calendar").GetAttribute("href"));
        Assert.DoesNotContain("show=", page.Find("#view-list").GetAttribute("href"));

        await DisposeComponentsAsync();
        page = ShowPage<MyTasksPage>();
        Assert.False(Asked()[^1].IsOpenOnly);
        Assert.Contains("All tasks", page.Find("#show-tasks-button").TextContent);
    }

    [Fact]
    public Task An_organisation_calendar_that_cannot_be_read_is_a_failed_load() => AssertFailsWithoutCalendarAsync(() => ShowCalendar());

    [Fact]
    public async Task A_personal_Named_view_holds_the_Calendar_its_week_and_what_it_shows_but_no_day()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = ShowCalendar("&span=week&day=2026-12-15");
        await page.Find("#show-tasks-button").ClickAsync();
        await page.Find("#task-filter-All").ChangeAsync(true);

        OpenViewMenu(page);
        page.EnterName("new-view-name", "My week");

        SavedViewSettings saved = Assert.Single(Server.Sent<ISavedViewService, NewViewForm>(service => service.CreateViewAsync(default!, default))).Settings;
        Assert.Equal((ViewLayout.Calendar, CalendarSpan.Week, TaskFilter.All), (saved.Layout, saved.CalendarSpan, saved.CompletionFilter));
    }

    [Fact]
    public void My_Tasks_opens_on_its_default_Calendar()
    {
        UseLanguage("en");
        SavedViewSettings settings = new() { Layout = ViewLayout.Calendar, CalendarSpan = CalendarSpan.Week, CompletionFilter = TaskFilter.All };
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(new SavedViewSummary(5, "My week", true, settings), true));
        Navigation.NavigateTo(MyTasksPage.ROUTE);

        IRenderedComponent<MyTasksPage> page = ShowPage<MyTasksPage>();

        Assert.Single(page.FindAll("#calendar.is-week"));
        Assert.False(Asked()[^1].IsOpenOnly);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_phone_has_the_small_month_and_the_days_list_and_nothing_to_drag_or_add(string code)
    {
        UseLanguage(code);
        Document.IsPhone = true;

        IRenderedComponent<MyTasksPage> page = ShowCalendar("&day=2026-12-10");

        Assert.Equal(["view-list", "view-calendar"], page.FindAll("#view-tabs [role=tab]").Select(tab => tab.Id));
        Assert.Contains("Judge the walk", page.Find("#calendar-phone").TextContent);
        Assert.Contains("Someday", page.Find("#calendar-phone").TextContent);
        Assert.Empty(page.FindAll("#calendar-phone :is([data-calendar-task], .calendar-add)"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task It_reads_again_when_the_readers_work_changes()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = ShowCalendar();

        Server.Answer<ITaskCalendarService, MyCalendar>(service => service.GetMineAsync(default!, default), new MyCalendar([TASKS[1]], []));
        await page.InvokeAsync(() => Feed.RaiseAsync(Feed.Watching.Single(item => item.Kind == LiveItemKind.MyWork)));

        page.WaitForAssertion(() => Assert.Equal(["Cape"], Names(page, "#calendar")));
    }

    [Fact]
    public async Task A_refused_task_of_ones_own_leaves_its_day_and_gives_back_its_name_and_project()
    {
        UseLanguage("en");
        TaskCompletionSource<long> adding = Server.Hold<ITaskService, long>(service => service.QuickAddAsync(default!, default));
        IRenderedComponent<MyTasksPage> page = ShowCalendar();
        await page.Find(ADD_TENTH).ClickAsync();
        await page.Find("#calendar-own-name").ChangeAsync("Ink the hero");
        page.Pick("calendar-own-project", 0);

        await page.Find(FORM).SubmitAsync();

        Assert.Empty(page.FindAll(FORM));
        Assert.Contains("Ink the hero", Names(page, "#calendar"));

        adding.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));
        page.WaitForAssertion(() => Assert.Equal("Ink the hero", page.Find("#calendar-own-name").GetAttribute("value")));
        Assert.Contains("Spring release", page.Find("#calendar-own-project").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Ink the hero", Names(page, "#calendar"));
    }

    [Fact]
    public async Task The_toolbar_adds_a_task_on_the_chosen_day_or_another()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = ShowCalendar("&day=2026-12-10");

        await page.Find("#calendar-add").ClickAsync();
        Assert.Equal("true", page.Find("#calendar-add").GetAttribute("aria-expanded"));
        await page.Find("#calendar-own-name").ChangeAsync("Sew the hem");
        page.Pick("calendar-own-project", 0);
        await page.Find("#calendar-add-day").ClickAsync();
        await page.Find("[data-date='2026-12-17']").ClickAsync();
        await page.Find(FORM).SubmitAsync();

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal(("Sew the hem", new DateOnly(2026, 12, 17)), (sent.Name, sent.OwnDueDate));
        Assert.Empty(page.FindAll(FORM));
    }

    private IRenderedComponent<MyTasksPage> ShowCalendar(string query = "")
    {
        Navigation.NavigateTo(CALENDAR + query);
        return ShowPage<MyTasksPage>();
    }

    private IReadOnlyList<CalendarQuery> Asked() => Server.Sent<ITaskCalendarService, CalendarQuery>(service => service.GetMineAsync(default!, default));

    /// <summary>Adds a task named by <paramref name="line" /> to the first project from the card of the tenth.</summary>
    private static async Task AddOnTenthAsync(IRenderedComponent<MyTasksPage> page, string line)
    {
        await page.Find(ADD_TENTH).ClickAsync();
        await page.Find("#calendar-own-name").ChangeAsync(line);
        await page.Find("#calendar-own-project").ClickAsync();
        await page.FindAll("#calendar-own-project-menu [role=option] button")[0].ClickAsync();
        await page.Find(FORM).SubmitAsync();
    }

    private void AnswerTakingNone() => Server.Answer<ITaskCalendarService, IReadOnlyList<ProjectChoice>>(service => service.GetProjectsTakingOwnAsync(default), []);

    private IReadOnlyList<QuickAddForm> Added() => Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default));
}
