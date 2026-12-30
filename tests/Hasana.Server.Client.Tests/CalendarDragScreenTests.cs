using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class CalendarDragScreenTests : DatedTasksContextBase
{
    private const long ASKED = 40;
    private const long ELSEWHERE = 41;
    private const string THIS_WEEK = "calendar-2026-12-06";
    private const string PANEL = "#calendar-unscheduled";
    private const string ADD_TENTH = "#calendar-add-2026-12-10";
    private const string PHONE_ADD = "#calendar-phone-add";
    private const string NEW_NAME = "#quick-add-none";

    private static readonly string CALENDAR_PATH = ProjectLink.CalendarPathOf(DefaultServerAnswers.LAUNCH);
    private static readonly DateOnly SEVENTH = new(2026, 12, 7);
    private static readonly DateOnly NINTH = new(2026, 12, 9);
    private static readonly DateOnly TENTH = new(2026, 12, 10);
    private static readonly DateOnly THIRTEENTH = new(2026, 12, 13);
    private static readonly TimelinePoint POINT = new(500, 300);
    private static readonly Guid TOKEN = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly SectionView WORK = new(null, null,
    [
        new TaskRow(SKETCH, "Sketch the hero", WorkStatus.InProgress, 0, MONA, StartDate: SEVENTH, DueDate: NINTH),
        new TaskRow(PAINT, "Paint", WorkStatus.ToDo, 0, MONA, DueDate: NINTH),
        new TaskRow(BETA, "Beta", WorkStatus.ToDo, 0, DueDate: NINTH, IsMilestone: true),
        new TaskRow(DONE_TASK, "Rig", WorkStatus.Done, 0, DueDate: SEVENTH),
        new TaskRow(LATE_TASK, "Light the set", WorkStatus.ToDo, 0, DueDate: SEVENTH),
        new TaskRow(ELSEWHERE, "Cape", WorkStatus.ToDo, 0, DueDate: SEVENTH),
        new TaskRow(UNDATED, "Someday", WorkStatus.ToDo, 0, MONA),
        new TaskRow(ASKED, "Frame the page", WorkStatus.ToDo, 0, IsInIntake: true),
    ]);

    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [WORK],
        CanAddOwn = true,
        DateRights =
        [
            new TaskDateRights(SKETCH, true, true, "Art"),
            new TaskDateRights(PAINT, true, false, "Art"),
            new TaskDateRights(BETA, true, false, "Art"),
            new TaskDateRights(LATE_TASK, false, false, "Lighting"),
            new TaskDateRights(ELSEWHERE, true, true, "Art") { IsOfAnotherProject = true },
            new TaskDateRights(UNDATED, true, false, "Art"),
            new TaskDateRights(ASKED, true, false, "Art"),
        ],
    };

    private readonly StubBrowserDragging _dragging = new();

    public CalendarDragScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH);
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult { UndoToken = TOKEN, Due = new DateMove(NINTH, TENTH) });
    }

    [Fact]
    public void Only_tasks_whose_dates_the_reader_may_change_in_this_project_are_there_to_drag()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        Assert.Equal(["20", "21", "30"], page.FindAll("#calendar [data-calendar-task]:not([data-timeline-fixed])").Select(task => task.GetAttribute("data-calendar-task")!).Order());
        Assert.Equal(NINTH.DayNumber.ToString(), page.FindAll($"#{THIS_WEEK} [data-calendar-day]")[3].GetAttribute("data-calendar-day"));
        Assert.True(Assert.Single(Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))).ShouldReadDateRights);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_task_dropped_on_another_day_takes_both_its_dates_along_and_offers_undo(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        await DragAsync(page, new CalendarDrag(SKETCH, TimelineDragStage.Moved, NINTH.DayNumber, TENTH.DayNumber, POINT));

        Assert.Equal(["--day: 2", "--day: 3", "--day: 4"], page.FindAll(".calendar-cell.is-landing").Select(cell => cell.GetAttribute("style")));
        Assert.Contains("Sketch the hero", page.Find(".timeline-carried").TextContent);
        Assert.Single(page.FindAll(".calendar-run.is-held"));
        Assert.Empty(Sent());

        await DragAsync(page, Drop(SKETCH, TENTH));

        ChangeDatesForm form = Assert.Single(Sent());
        Assert.Equal((SKETCH, SEVENTH.AddDays(1), TENTH, true), (form.TaskId, form.Start!.Date, form.Due!.Date, form.IsNoticeHeld));
        Assert.Equal((SEVENTH, NINTH), (form.Seen!.Start, form.Seen.Due));
        Assert.Equal(("Sketch the hero", TOKEN), (Assert.Single(Offers).TaskName, Offers[0].UndoToken));
        Assert.Empty(page.FindAll(".is-landing, .is-held, .timeline-carried"));
    }

    [Theory]
    [InlineData(PAINT)]
    [InlineData(BETA)]
    public async Task A_task_with_no_start_date_moves_its_Due_date_alone_onto_a_day_off_too(long taskId)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        DateOnly friday = new(2026, 12, 11);

        await DragAsync(page, Drop(taskId, friday));

        ChangeDatesForm form = Assert.Single(Sent());
        Assert.Equal((taskId, null, friday), (form.TaskId, form.Start, form.Due!.Date));
    }

    [Theory]
    [InlineData(TimelineDragStage.Dropped, null)]
    [InlineData(TimelineDragStage.Dropped, 9)]
    [InlineData(TimelineDragStage.Cancelled, 10)]
    public async Task A_task_let_go_off_the_days_or_where_it_was_or_given_up_stays(TimelineDragStage end, int? day)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        await DragAsync(page, new CalendarDrag(PAINT, TimelineDragStage.Moved, NINTH.DayNumber, TENTH.DayNumber, POINT));

        await DragAsync(page, new CalendarDrag(PAINT, end, NINTH.DayNumber, day is { } known ? new DateOnly(2026, 12, known).DayNumber : null, POINT));

        Assert.Empty(Sent());
        Assert.Empty(page.FindAll(".is-landing, .is-held, .timeline-carried"));
    }

    [Theory]
    [InlineData("en", LATE_TASK, "Only a lead or Dispatcher of Lighting can change these dates.")]
    [InlineData("en", DONE_TASK, "A closed task's dates cannot be changed.")]
    [InlineData("en", ELSEWHERE, "This task belongs to another project. Open it to change its dates.")]
    [InlineData("ar", ASKED, "في طلبات الفريق: يُحدَّد تاريخها حين يلتزم الفريق")]
    public async Task Trying_to_drag_a_task_that_stays_says_why(string code, long taskId, string words)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        await DragAsync(page, new CalendarDrag(taskId, TimelineDragStage.Refused, SEVENTH.DayNumber, TENTH.DayNumber, POINT));

        Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
        Assert.Empty(Sent());
        Assert.Empty(page.FindAll(".is-landing, .timeline-carried"));
    }

    [Theory]
    [InlineData("en", true, false, "Only Mona Al-Saud, or a lead or Dispatcher of Lighting, can change these dates.")]
    [InlineData("ar", false, false, "لا يغيّر هذه التواريخ إلا قائد فريق Lighting أو أحد موزّعيه.")]
    [InlineData("en", false, true, "Only someone who may change this milestone can change its date.")]
    public async Task A_task_another_project_owns_says_who_may_move_it_to_a_reader_who_may_not(string code, bool isAssigned, bool isMilestone, string words)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with
        {
            Sections = [WORK with { Tasks = [new TaskRow(ELSEWHERE, "Cape", WorkStatus.ToDo, 0, isAssigned ? MONA : null, DueDate: SEVENTH, IsMilestone: isMilestone)] }],
            DateRights = [new TaskDateRights(ELSEWHERE, false, false, "Lighting") { IsOfAnotherProject = true }],
        });
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        await DragAsync(page, new CalendarDrag(ELSEWHERE, TimelineDragStage.Refused, SEVENTH.DayNumber, TENTH.DayNumber, POINT));

        Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
    }

    [Theory]
    [InlineData(true, "A closed task's dates cannot be changed.")]
    [InlineData(false, "Only a lead or Dispatcher of Art can change these dates.")]
    public async Task A_task_completed_or_reassigned_while_it_is_dragged_says_why_it_now_stays(bool isCompleted, string words)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        await DragAsync(page, new CalendarDrag(PAINT, TimelineDragStage.Moved, NINTH.DayNumber, TENTH.DayNumber, POINT));
        TaskRow now = isCompleted ? WORK.Tasks[1] with { Status = WorkStatus.Done } : WORK.Tasks[1] with { Assignee = null };
        await ShowLiveAsync(page, LAUNCH with { Sections = [WORK with { Tasks = [now] }], DateRights = isCompleted ? [] : [new TaskDateRights(PAINT, false, false, "Art")] });

        await DragAsync(page, new CalendarDrag(PAINT, TimelineDragStage.Refused, NINTH.DayNumber, TENTH.DayNumber, POINT));

        Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
        Assert.Empty(Sent());
        Assert.Empty(page.FindAll(".is-landing, .is-held, .timeline-carried"));
    }

    [Fact]
    public async Task A_task_held_while_the_page_turns_lands_in_the_other_month()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        DateOnly landed = new(2027, 1, 13);
        await DragAsync(page, new CalendarDrag(PAINT, TimelineDragStage.Moved, NINTH.DayNumber, TENTH.DayNumber, POINT));

        await page.InvokeAsync(() => _dragging.TurnCalendarAsync(1));

        Assert.Equal("January 2027", page.Find("#calendar-heading").TextContent);
        Assert.Contains("Paint", page.Find(".timeline-carried").TextContent);
        await page.InvokeAsync(() => _dragging.TurnCalendarAsync(-1));
        Assert.Single(Elements.Shown);
        await page.InvokeAsync(() => _dragging.TurnCalendarAsync(1));

        await DragAsync(page, Drop(PAINT, landed));

        Assert.Equal(landed, Assert.Single(Sent()).Due!.Date);
    }

    [Theory]
    [InlineData("en", "This task's dates have changed meanwhile, so the drop was not saved. It is shown on its current dates.")]
    [InlineData("ar", "تغيّرت تواريخ هذه المهمة في هذه الأثناء، فلم يُحفظ نقلها. تظهر الآن في تواريخها الحالية.")]
    public async Task Dates_that_changed_during_the_drag_are_told_to_the_server_as_they_were_and_stay_as_they_are_now(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        await DragAsync(page, new CalendarDrag(PAINT, TimelineDragStage.Moved, NINTH.DayNumber, TENTH.DayNumber, POINT));
        TaskRow moved = WORK.Tasks[1] with { DueDate = new DateOnly(2026, 12, 17) };
        await ShowLiveAsync(page, LAUNCH with { Sections = [WORK with { Tasks = [moved] }] });
        Server.Refuse<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), Refusal.DatesChanged);

        await DragAsync(page, Drop(PAINT, TENTH));

        Assert.Equal(NINTH, Assert.Single(Sent()).Seen!.Due);
        Assert.Contains(words, page.Find(".timeline-refusal [role=alert]").TextContent);
        Assert.Single(page.FindAll($"#calendar-2026-12-13-task-{PAINT}"));
        Assert.Empty(Offers);
    }

    [Fact]
    public async Task A_dependent_the_last_drop_shifted_is_moved_from_the_dates_the_calendar_now_shows()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        TaskRow sketch = WORK.Tasks[0] with { StartDate = SEVENTH.AddDays(1), DueDate = TENTH };
        TaskRow paint = WORK.Tasks[1] with { DueDate = THIRTEENTH };
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [WORK with { Tasks = [sketch, paint] }] });
        await DragAsync(page, Drop(SKETCH, TENTH));

        await DragAsync(page, new CalendarDrag(PAINT, TimelineDragStage.Moved, THIRTEENTH.DayNumber, THIRTEENTH.AddDays(1).DayNumber, POINT));
        await DragAsync(page, new CalendarDrag(PAINT, TimelineDragStage.Dropped, THIRTEENTH.DayNumber, THIRTEENTH.AddDays(1).DayNumber, POINT));

        ChangeDatesForm form = Sent()[^1];
        Assert.Equal((PAINT, THIRTEENTH, THIRTEENTH.AddDays(1)), (form.TaskId, form.Seen!.Due, form.Due!.Date));
    }

    [Theory]
    [InlineData("en", "You may not change its Due date")]
    [InlineData("ar", "لا يمكنك تغيير تاريخ استحقاقها")]
    public async Task The_message_after_a_drop_lists_the_dependents_that_moved_and_those_kept(string code, string noRight)
    {
        UseLanguage(code);
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult
        {
            UndoToken = TOKEN,
            Due = new DateMove(NINTH, TENTH),
            Shifted = [new ShiftedTask(PAINT, "Paint", new DateMove(NINTH, TENTH), default)],
            Kept = [new KeptTask(LATE_TASK, "Light the set", ShiftKeptReason.NoRight)],
        });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        await DragAsync(page, Drop(SKETCH, TENTH));

        Assert.Contains("Paint", Assert.Single(message.FindAll("#date-undo-shifted .shifted-task")).TextContent);
        string kept = Assert.Single(message.FindAll("#date-undo-kept .kept-task")).TextContent;
        Assert.Contains("Light the set", kept);
        Assert.Contains(noRight, kept);
        Assert.Single(message.FindAll("#undo-button"));
    }

    [Fact]
    public async Task A_drop_the_server_never_took_says_so()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        Server.Fault<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new HttpRequestException("offline"));

        await DragAsync(page, Drop(PAINT, TENTH));

        Assert.Equal("The dates were not saved. Try again.", page.Find("#timeline-note").TextContent.Trim());
        Assert.Empty(page.FindAll(".is-landing, .is-held"));
    }

    [Theory]
    [InlineData("en", "Unscheduled")]
    [InlineData("ar", "غير مجدولة")]
    public async Task The_Unscheduled_panel_opens_from_its_count_and_gives_a_task_the_Due_date_it_is_dropped_on(string code, string heading)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        Assert.Empty(page.FindAll(PANEL));
        Assert.Equal((heading, "2"), (page.Find($"{PANEL}-toggle").FirstChild!.TextContent.Trim(), page.Find($"{PANEL}-toggle .badge").TextContent));

        await page.Find($"{PANEL}-toggle").ClickAsync();

        Assert.Equal(["Someday", "Frame the page"], page.FindAll($"{PANEL} .timeline-task-name").Select(name => name.TextContent.Trim()));
        Assert.Equal(["22"], page.FindAll($"{PANEL} li:not([data-timeline-fixed])").Select(item => item.GetAttribute("data-timeline-unscheduled")));

        await DragAsync(page, new CalendarDrag(UNDATED, TimelineDragStage.Moved, null, TENTH.DayNumber, POINT));
        Assert.Equal("--day: 4", Assert.Single(page.FindAll(".calendar-cell.is-landing")).GetAttribute("style"));

        await DragAsync(page, Drop(UNDATED, TENTH));

        ChangeDatesForm form = Assert.Single(Sent());
        Assert.Equal((UNDATED, null, TENTH), (form.TaskId, form.Start, form.Due!.Date));
    }

    [Fact]
    public async Task The_Unscheduled_panel_and_its_count_follow_the_Filter()
    {
        UseLanguage("en");
        FilterGroup late = ReadyFilters.Of(ReadyFilter.Late);
        Server.Answer<IProjectService, ProjectQuery, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            query => query.Where is null ? LAUNCH : LAUNCH with { Sections = [WORK with { Tasks = [.. WORK.Tasks.Where(task => task.Id != ASKED)] }] });
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        await page.Find($"{PANEL}-toggle").ClickAsync();
        Assert.Equal("2", page.Find($"{PANEL}-toggle .badge").TextContent);

        await page.InvokeAsync(() => Navigation.NavigateTo(CALENDAR_PATH.WithFilter(FilterAddress.Write(late))));

        Assert.Equal("1", page.Find($"{PANEL}-toggle .badge").TextContent);
        Assert.Equal(["Someday"], page.FindAll($"{PANEL} .timeline-task-name").Select(name => name.TextContent.Trim()));
    }

    [Fact]
    public void With_every_task_dated_there_is_no_Unscheduled_button()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [WORK with { Tasks = [WORK.Tasks[0]] }] });

        Assert.Empty(ShowKeepingOffers(CALENDAR_PATH).FindAll($"{PANEL}-toggle"));
    }

    [Theory]
    [InlineData("en", "Add a task on ")]
    [InlineData("ar", "إضافة مهمة في ")]
    public async Task The_plus_on_a_day_adds_the_readers_own_task_due_then(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, long>(service => service.QuickAddAsync(default!, default), 50);
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        Assert.StartsWith(words, page.Find(ADD_TENTH).GetAttribute("aria-label"));

        await page.Find(ADD_TENTH).ClickAsync();

        Assert.Equal("--day: 4", page.Find(".calendar-adding").GetAttribute("style"));
        Assert.Equal(NEW_NAME[1..], Elements.Focused[^1]);
        Assert.Empty(page.FindAll(".calendar-adding [id^=quick-add-template]"));

        await page.Find(NEW_NAME).ChangeAsync("Ink the hero");
        await page.Find(".calendar-adding form").SubmitAsync();

        QuickAddForm form = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, "Ink the hero", TENTH), (form.ProjectId, form.Name, form.OwnDueDate));
        Assert.Empty(page.FindAll(".calendar-adding"));
        Assert.Equal(ADD_TENTH[1..], Elements.Focused[^1]);
    }

    [Fact]
    public async Task A_task_added_on_a_day_shows_there_before_the_server_answers_and_opens_only_then()
    {
        UseLanguage("en");
        TaskCompletionSource<long> adding = Server.Hold<ITaskService, long>(service => service.QuickAddAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        await AddOnTenthAsync(page, "Ink the hero");

        Assert.Empty(page.FindAll(".calendar-adding"));
        AngleSharp.Dom.IElement added = page.FindAll("#calendar .calendar-task").Single(task => task.TextContent.Contains("Ink the hero", StringComparison.Ordinal));
        added.QuerySelector(".calendar-task-open")!.Click();
        Assert.Empty(page.FindAll("#task-pane"));

        adding.SetResult(50);
        page.WaitForAssertion(() => Assert.DoesNotContain("Ink the hero", page.Find("#calendar").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_refused_task_leaves_its_day_and_gives_back_what_was_typed()
    {
        UseLanguage("en");
        TaskCompletionSource<long> adding = Server.Hold<ITaskService, long>(service => service.QuickAddAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        await AddOnTenthAsync(page, "Ink the hero");
        Server.Hold<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default));

        adding.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));

        page.WaitForAssertion(() => Assert.Equal("Ink the hero", page.Find(NEW_NAME).GetAttribute("value")));
        Assert.Equal("--day: 4", page.Find(".calendar-adding").GetAttribute("style"));
        Assert.DoesNotContain(page.FindAll("#calendar .calendar-task"), task => task.TextContent.Contains("Ink the hero", StringComparison.Ordinal));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task Escape_and_turning_the_page_away_from_the_day_give_up_adding()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);
        await page.Find(ADD_TENTH).ClickAsync();

        await page.Find(NEW_NAME).KeyDownAsync("Escape");

        Assert.Empty(page.FindAll(".calendar-adding"));
        Assert.Equal(ADD_TENTH[1..], Elements.Focused[^1]);

        await page.Find(ADD_TENTH).ClickAsync();
        await page.Find("[data-calendar-turn='1'] button").ClickAsync();

        Assert.Empty(page.FindAll(".calendar-adding"));
    }

    [Fact]
    public void Whoever_may_not_assign_themselves_here_has_no_plus()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { CanAddOwn = false });

        Assert.Empty(ShowKeepingOffers(CALENDAR_PATH).FindAll($".calendar-add, {PHONE_ADD}"));
    }

    [Theory]
    [InlineData("en", "Add task", "Add a task on Thursday 10 December", "Cancel")]
    [InlineData("ar", "إضافة مهمة", "إضافة مهمة في الخميس 10 ديسمبر", "إلغاء")]
    public async Task On_a_phone_the_chosen_day_adds_the_readers_own_task_which_shows_there_at_once(string code, string words, string label, string cancel)
    {
        UseLanguage(code);
        TaskCompletionSource<long> adding = Server.Hold<ITaskService, long>(service => service.QuickAddAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers($"{CALENDAR_PATH}&day=2026-12-10");
        Assert.Equal((words, label), (page.Find(PHONE_ADD).TextContent.Trim(), page.Find(PHONE_ADD).GetAttribute("aria-label")));

        await page.Find(PHONE_ADD).ClickAsync();

        Assert.Equal(cancel, page.Find(PHONE_ADD).TextContent.Trim());
        Assert.Equal(NEW_NAME[1..], Elements.Focused[^1]);
        Assert.Single(page.FindAll(NEW_NAME));

        await page.Find(NEW_NAME).ChangeAsync("Ink the hero");
        await page.Find("#calendar-phone form").SubmitAsync();

        Assert.Equal(TENTH, Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default))).OwnDueDate);
        Assert.Empty(page.FindAll("#calendar-phone form"));
        Assert.Contains("Ink the hero", page.Find("#calendar-chosen").TextContent, StringComparison.Ordinal);

        adding.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));
        page.WaitForAssertion(() => Assert.Equal("Ink the hero", page.Find($"#calendar-phone {NEW_NAME}").GetAttribute("value")));
    }

    [Fact]
    public async Task On_a_phone_the_task_being_added_goes_with_the_reader_to_another_day_and_is_left_by_the_same_button()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, long>(service => service.QuickAddAsync(default!, default), 50);
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers($"{CALENDAR_PATH}&day=2026-12-10");
        await page.Find(PHONE_ADD).ClickAsync();
        await page.Find(PHONE_ADD).ClickAsync();
        Assert.Empty(page.FindAll(NEW_NAME));

        await page.Find(PHONE_ADD).ClickAsync();
        await page.Find(NEW_NAME).ChangeAsync("Ink the hero");
        await page.Find("#calendar-day-2026-12-17").ClickAsync();
        await page.Find("#calendar-phone form").SubmitAsync();

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal(("Ink the hero", new DateOnly(2026, 12, 17)), (sent.Name, sent.OwnDueDate));
        Assert.Equal(PHONE_ADD[1..], Elements.Focused[^1]);
    }

    [Theory]
    [InlineData("en", -80, 10, "January 2027")]
    [InlineData("en", 80, -10, "November 2026")]
    [InlineData("ar", 80, 10, "يناير 2027")]
    [InlineData("en", -80, 60, "December 2026")]
    [InlineData("en", -20, 0, "December 2026")]
    public async Task On_a_phone_a_swipe_along_the_days_turns_the_month(string code, double along, double down, string month)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        await page.Find(".calendar-days").TriggerEventAsync("ontouchstart", new TouchEventArgs { Touches = [new TouchPoint { ClientX = 200, ClientY = 300 }] });
        await page.Find(".calendar-days").TriggerEventAsync("ontouchend", new TouchEventArgs { ChangedTouches = [new TouchPoint { ClientX = 200 + along, ClientY = 300 + down }] });

        Assert.Equal(month, page.Find("#calendar-heading").TextContent);
    }

    [Fact]
    public async Task Today_stands_with_the_chosen_day_of_a_phone_only_while_that_is_another()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowKeepingOffers($"{CALENDAR_PATH}&day=2026-12-10");

        await page.Find("#calendar-phone-today").ClickAsync();

        Assert.Equal("true", page.Find("#calendar-day-2026-12-08").GetAttribute("aria-pressed"));
        Assert.Empty(page.FindAll("#calendar-phone-today"));
    }

    [Theory]
    [InlineData("calendar", true)]
    [InlineData("calendar", false)]
    [InlineData("timeline", true)]
    [InlineData("timeline", false)]
    public void On_a_phone_what_picks_the_tasks_shares_one_line_with_the_common_filters(string view, bool isPhone)
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument { IsPhone = isPhone });

        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(view == "calendar" ? CALENDAR_PATH : ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));

        Assert.Equal(isPhone ? 1 : 0, page.FindAll(".filter-bar + .view-tools > #show-tasks-button").Count);
        Assert.Single(page.FindAll("#show-tasks-button"));
        Assert.Single(page.FindAll("#filter-button"));
    }

    [Fact]
    public void A_phone_has_nothing_to_drag_and_lists_the_undated_tasks()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowKeepingOffers(CALENDAR_PATH);

        Assert.Empty(page.FindAll("#calendar-phone :is([data-calendar-task], [data-calendar-day], [data-timeline-unscheduled], .calendar-add)"));
        Assert.Contains("Someday", page.Find("#calendar-phone").TextContent);
        AssertFitsAPhone(page);
    }

    /// <summary>Letting a task go that a drag took hold of on its Due date, or beside the calendar when it has none.</summary>
    private static CalendarDrag Drop(long taskId, DateOnly to) => new(taskId, TimelineDragStage.Dropped, WORK.Tasks.Single(task => task.Id == taskId).DueDate?.DayNumber, to.DayNumber, POINT);

    /// <summary>Has the page read the project anew as <paramref name="now" />, as after a change by someone else.</summary>
    private Task ShowLiveAsync(IRenderedComponent<ProjectPage> page, ProjectDetail now)
    {
        DefaultServerAnswers.AnswerProject(Server, now);
        return page.InvokeAsync(() => Feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
    }

    private Task DragAsync(IRenderedComponent<ProjectPage> page, CalendarDrag drag) => page.InvokeAsync(() => _dragging.DragOnCalendarAsync(drag));

    private IReadOnlyList<ChangeDatesForm> Sent() => Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default));

    private static async Task AddOnTenthAsync(IRenderedComponent<ProjectPage> page, string name)
    {
        await page.Find(ADD_TENTH).ClickAsync();
        await page.Find(NEW_NAME).ChangeAsync(name);
        await page.Find(".calendar-adding form").SubmitAsync();
    }
}
