using System.Globalization;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineDragScreenTests : ProjectPageContextBase
{
    private const long SPAN = 20;
    private const long DUE_ONLY = 21;
    private const long BETA = 22;
    private const long INTAKE = 23;
    private const long DONE = 24;
    private const long AGES = 25;
    private const long OTHER_TEAMS = 26;
    private const long UNASSIGNED = 27;
    private const long OTHERS_MILESTONE = 28;
    private const long NO_TEAM = 29;

    private static readonly DateOnly START = new(2026, 12, 6);
    private static readonly DateOnly DUE = new(2026, 12, 10);
    private static readonly Guid TOKEN = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly SectionView WORK = new(null, null,
    [
        new TaskRow(SPAN, "Sketch the hero", WorkStatus.InProgress, 0, MONA, StartDate: START, DueDate: DUE),
        new TaskRow(DUE_ONLY, "Ink the hero", WorkStatus.ToDo, 0, MONA, DueDate: DUE),
        new TaskRow(BETA, "Beta", WorkStatus.ToDo, 0, DueDate: DUE, IsMilestone: true),
        new TaskRow(INTAKE, "Rig the cape", WorkStatus.ToDo, 0, DueDate: DUE),
        new TaskRow(DONE, "Brief", WorkStatus.Done, 0, MONA, StartDate: START, DueDate: DUE),
        new TaskRow(AGES, "Long running", WorkStatus.InProgress, 0, MONA, StartDate: new DateOnly(2020, 12, 31), DueDate: DUE),
        new TaskRow(OTHER_TEAMS, "Light the set", WorkStatus.ToDo, 0, MONA, DueDate: DUE),
        new TaskRow(UNASSIGNED, "Build the set", WorkStatus.ToDo, 0, DueDate: DUE),
        new TaskRow(OTHERS_MILESTONE, "Sign-off", WorkStatus.ToDo, 0, DueDate: DUE, IsMilestone: true),
        new TaskRow(NO_TEAM, "Sew the cape", WorkStatus.ToDo, 0, DueDate: DUE),
    ]);

    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [WORK],
        DateRights =
        [
            new TaskDateRights(SPAN, true, true, "Art"),
            new TaskDateRights(DUE_ONLY, true, true, "Art"),
            new TaskDateRights(BETA, true, false, "Art"),
            new TaskDateRights(INTAKE, true, false, "Art"),
            new TaskDateRights(AGES, true, true, "Art"),
            new TaskDateRights(OTHER_TEAMS, false, false, "Lighting"),
            new TaskDateRights(UNASSIGNED, false, false, "Lighting"),
            new TaskDateRights(OTHERS_MILESTONE, false, false, "Lighting"),
            new TaskDateRights(NO_TEAM, false, false, null),
        ],
    };

    private static readonly ProjectDetail SPAN_ALONE = LAUNCH with
    {
        Dates = new ProjectDates(new DateOnly(2026, 11, 2), null, null, IsLate: false),
        Sections = [WORK with { Tasks = [WORK.Tasks[0]] }],
    };

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubChangeFeed _feed = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private readonly List<UndoOffer> _offers = [];

    public TimelineDragScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH);
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult { UndoToken = TOKEN, Due = new DateMove(DUE, DUE.AddDays(3)) });
    }

    [Theory]
    [InlineData(SPAN, TimelineGrip.Bar, 3, "2026-12-09", "2026-12-13")]
    [InlineData(SPAN, TimelineGrip.Bar, -4, "2026-12-02", "2026-12-06")]
    [InlineData(SPAN, TimelineGrip.Start, -2, "2026-12-04", null)]
    [InlineData(SPAN, TimelineGrip.Start, 9, "2026-12-10", null)]
    [InlineData(SPAN, TimelineGrip.Due, 3, null, "2026-12-13")]
    [InlineData(SPAN, TimelineGrip.Due, -9, null, "2026-12-06")]
    [InlineData(DUE_ONLY, TimelineGrip.Bar, 2, null, "2026-12-12")]
    [InlineData(DUE_ONLY, TimelineGrip.Start, -3, "2026-12-07", null)]
    [InlineData(BETA, TimelineGrip.Bar, 1, null, "2026-12-11")]
    public async Task A_drop_sends_the_dates_the_bar_was_drawn_on_and_offers_undo(long taskId, TimelineGrip grip, int days, string? start, string? due)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        await DragAsync(page, new TimelineDrag(taskId, grip, TimelineDragStage.Moved, days, 0, 0));
        Assert.Empty(Sent());
        await DragAsync(page, new TimelineDrag(taskId, grip, TimelineDragStage.Dropped, days, 0, 0));

        ChangeDatesForm form = Assert.Single(Sent());
        Assert.Equal((taskId, Day(start), Day(due), true), (form.TaskId, form.Start?.Date, form.Due?.Date, form.IsNoticeHeld));
        Assert.Equal((start is null, due is null), (form.Start is null, form.Due is null));
        UndoOffer offer = Assert.Single(_offers);
        Assert.Equal((WORK.Tasks.Single(task => task.Id == taskId).Name, TOKEN), (offer.TaskName, offer.UndoToken));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_dragged_bar_is_drawn_on_the_days_it_comes_to_with_its_dates_over_it_and_stays_there_until_it_is_saved(string code)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, SPAN_ALONE);
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        (int left, int width) = PlaceOf(page, SPAN);

        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Moved, 3, 0, 0));

        Assert.Equal((left + 3 * 34, width), PlaceOf(page, SPAN));
        Assert.Equal($"{new DateOnly(2026, 12, 9):d} – {new DateOnly(2026, 12, 13):d}", page.Find("#timeline-task-20 .timeline-moving").TextContent.Trim());

        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Start, TimelineDragStage.Moved, -1, 0, 0));
        Assert.Equal((left - 34, width + 34), PlaceOf(page, SPAN));

        TaskCompletionSource<DateChangeResult> saving = Server.HoldNext<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default));
        Task drop = DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Start, TimelineDragStage.Dropped, -1, 0, 0));
        Assert.Equal((left - 34, width + 34), PlaceOf(page, SPAN));

        DefaultServerAnswers.AnswerProject(Server, SPAN_ALONE with { Sections = [WORK with { Tasks = [WORK.Tasks[0] with { StartDate = START.AddDays(-1) }] }] });
        saving.SetResult(new DateChangeResult { UndoToken = TOKEN });
        await drop;

        Assert.Equal((left - 34, width + 34), PlaceOf(page, SPAN));
        Assert.Empty(page.FindAll(".timeline-moving"));
    }

    [Fact]
    public async Task A_drag_given_up_or_let_go_where_it_began_changes_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        (int, int) place = PlaceOf(page, SPAN);

        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Moved, 5, 0, 0));
        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Cancelled, 5, 0, 0));
        Assert.Equal(place, PlaceOf(page, SPAN));

        await DragAsync(page, new TimelineDrag(DUE_ONLY, TimelineGrip.Start, TimelineDragStage.Moved, 2, 0, 0));
        await DragAsync(page, new TimelineDrag(DUE_ONLY, TimelineGrip.Start, TimelineDragStage.Dropped, 2, 0, 0));
        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Dropped, 0, 0, 0));

        Assert.Equal(place, PlaceOf(page, SPAN));
        Assert.Empty(page.FindAll(".is-moving"));
        Assert.Empty(Sent());
        Assert.Empty(_offers);
    }

    [Fact]
    public async Task A_bar_dragged_past_the_chart_stops_at_its_last_day()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, SPAN_ALONE);
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        int width = int.Parse(page.Find("#timeline-scroll").GetAttribute("style")!.Split("--timeline-width: ")[1].Split("px")[0]);

        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Moved, 100_000, 0, 0));
        (int left, int length) = PlaceOf(page, SPAN);
        Assert.Equal((width, 5 * 34), (left + length, length));

        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Moved, -100_000, 0, 0));
        Assert.Equal((0, 5 * 34), PlaceOf(page, SPAN));
    }

    [Fact]
    public async Task A_refused_drop_says_why_and_puts_the_bar_back()
    {
        UseLanguage("en");
        Server.Refuse<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), Refusal.DueDateNotAllowed);
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        (int, int) place = PlaceOf(page, SPAN);

        await DropAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Dropped, 5, 0, 0));

        Assert.Contains("Only the assignee, or a lead or Dispatcher of the task's team, can change the Due date.", page.Find("[role=alert]").TextContent);
        Assert.Equal(place, PlaceOf(page, SPAN));
        Assert.Empty(_offers);
    }

    [Theory]
    [InlineData("en", "The dates were not saved. Try again.")]
    [InlineData("ar", "لم تُحفظ التواريخ. حاول مرة أخرى.")]
    public async Task A_drop_the_server_never_took_puts_the_bar_back_and_says_the_dates_were_not_saved(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        (int, int) place = PlaceOf(page, SPAN);

        foreach (Exception failure in new Exception[] { new HttpRequestException("offline"), new RemoteServiceException("fault", 500), new RemoteServiceException("signed out", 401) })
        {
            Server.Fault<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), failure);
            await DropAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Dropped, 5, 400, 300));

            Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
            Assert.Equal(place, PlaceOf(page, SPAN));
            await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Moved, 1, 0, 0));
            Assert.Empty(page.FindAll("#timeline-note"));
            await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Cancelled, 1, 0, 0));
        }

        Assert.Empty(_offers);
    }

    [Theory]
    [InlineData(TimelineGrip.Bar, "2026-12-09", "2026-12-13")]
    [InlineData(TimelineGrip.Due, "2026-12-06", "2026-12-13")]
    [InlineData(TimelineGrip.Start, "2026-12-09", "2026-12-10")]
    public async Task A_drop_saves_the_dates_as_drawn_when_someone_else_changed_them_during_the_drag(TimelineGrip grip, string start, string due)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        await DragAsync(page, new TimelineDrag(SPAN, grip, TimelineDragStage.Moved, 2, 0, 0));

        await ChangeMeanwhileAsync(page, WORK.Tasks[0] with { StartDate = START.AddDays(14), DueDate = DUE.AddDays(20) });
        await DropAsync(page, new TimelineDrag(SPAN, grip, TimelineDragStage.Dropped, 3, 0, 0));

        ChangeDatesForm form = Assert.Single(Sent());
        Assert.Equal((Day(start), Day(due)), (form.Start?.Date, form.Due?.Date));
    }

    [Theory]
    [InlineData(TimelineGrip.Bar)]
    [InlineData(TimelineGrip.Start)]
    [InlineData(TimelineGrip.Due)]
    public async Task A_bar_brought_back_to_where_its_drag_began_leaves_the_dates_someone_else_saved_meanwhile(TimelineGrip grip)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        await DragAsync(page, new TimelineDrag(SPAN, grip, TimelineDragStage.Moved, 2, 0, 0));
        await ChangeMeanwhileAsync(page, WORK.Tasks[0] with { StartDate = START.AddDays(14), DueDate = DUE.AddDays(20) });

        await DropAsync(page, new TimelineDrag(SPAN, grip, TimelineDragStage.Dropped, 0, 0, 0));

        Assert.Empty(Sent());
        Assert.Empty(_offers);
        Assert.Empty(page.FindAll(".is-moving"));
    }

    [Fact]
    public async Task A_bar_that_may_no_longer_move_during_its_drag_goes_back_to_the_dates_it_has()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        (int, int) place = PlaceOf(page, SPAN);
        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Moved, 2, 0, 0));
        await ChangeMeanwhileAsync(page, WORK.Tasks[0] with { Status = WorkStatus.Done });

        await DragAsync(page, new TimelineDrag(SPAN, TimelineGrip.Bar, TimelineDragStage.Refused, 3, 0, 0));

        Assert.Equal(place, PlaceOf(page, SPAN));
        Assert.Empty(page.FindAll(".is-moving"));
        Assert.Equal("A closed task's dates cannot be changed.", page.Find("#timeline-note").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", WorkStatus.InProgress, "This task belongs to another project. Open it to change its dates.")]
    [InlineData("ar", WorkStatus.InProgress, "هذه المهمة تابعة لمشروع آخر. افتحها لتغيير تواريخها.")]
    [InlineData("en", WorkStatus.Done, "A closed task's dates cannot be changed.")]
    public async Task A_task_outside_the_project_stays_still_and_says_why(string code, WorkStatus status, string words)
    {
        UseLanguage(code);
        const long engine = 50;
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with
        {
            Dependencies = new ProjectDependencies { OutsideTasks = [new TaskRow(engine, "Engine upgrade", status, 0, MONA, StartDate: START, DueDate: DUE)] },
        });
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        await DragAsync(page, new TimelineDrag(engine, TimelineGrip.Bar, TimelineDragStage.Refused, 1, 400, 300));

        Assert.True(page.Find("#timeline-task-50").HasAttribute("data-timeline-fixed"));
        Assert.Empty(Grips(page, engine));
        Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
        Assert.Empty(Sent());
    }

    [Fact]
    public void Only_the_edges_the_reader_may_move_are_there_to_drag_and_other_bars_are_fixed()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(1, _dragging.TimelinesEnabled);
        Assert.Equal(["Start", "Due"], Grips(page, SPAN));
        Assert.Equal(["Start"], Grips(page, DUE_ONLY));
        Assert.All([BETA, INTAKE, DONE, AGES, OTHER_TEAMS], id => Assert.Empty(Grips(page, id)));
        Assert.Equal(["timeline-task-24", "timeline-task-25", "timeline-task-26", "timeline-task-27", "timeline-task-28", "timeline-task-29"],
            page.FindAll("[data-timeline-fixed]").Select(bar => bar.Id));
        Assert.True(Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1].ShouldReadDateRights);
    }

    [Theory]
    [InlineData("en", OTHER_TEAMS, "Only Mona Al-Saud, or a lead or Dispatcher of Lighting, can change these dates.")]
    [InlineData("ar", OTHER_TEAMS, "لا يغيّر هذه التواريخ إلا Mona Al-Saud أو قائد فريق Lighting أو أحد موزّعيه.")]
    [InlineData("en", UNASSIGNED, "Only a lead or Dispatcher of Lighting can change these dates.")]
    [InlineData("ar", UNASSIGNED, "لا يغيّر هذه التواريخ إلا قائد فريق Lighting أو أحد موزّعيه.")]
    [InlineData("en", OTHERS_MILESTONE, "Only someone who may change this milestone can change its date.")]
    [InlineData("ar", OTHERS_MILESTONE, "لا يغيّر تاريخ هذا المعلم إلا من يحق له تغيير المعلم نفسه.")]
    [InlineData("en", NO_TEAM, "Only the assignee, or a lead or Dispatcher of the task's team, can change the Due date.")]
    [InlineData("en", DONE, "A closed task's dates cannot be changed.")]
    [InlineData("ar", DONE, "لا يمكن تغيير تواريخ مهمة مغلقة.")]
    [InlineData("en", AGES, "This bar reaches too far from today to drag. Open the task to change its dates.")]
    [InlineData("ar", AGES, "يمتد هذا الشريط بعيدًا عن اليوم فلا يمكن سحبه. افتح المهمة لتغيير تواريخها.")]
    public async Task Trying_to_drag_a_bar_that_stays_still_says_who_may_change_its_dates_or_why_for_a_few_seconds(string code, long taskId, string words)
    {
        string direction = UseLanguage(code).HtmlDirection;
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        (int, int) place = PlaceOf(page, taskId);

        await DragAsync(page, new TimelineDrag(taskId, TimelineGrip.Bar, TimelineDragStage.Refused, 1, 400, 300));

        Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
        Assert.Equal(direction, page.Find("#timeline-note p").GetAttribute("dir"));
        Assert.Equal((null, "--x: 400px; --y: 300px"), (page.Find("#timeline-note").GetAttribute("dir"), page.Find("#timeline-note").GetAttribute("style")));
        Assert.Equal(place, PlaceOf(page, taskId));
        Assert.Empty(Sent());

        _clock.Advance(TimeSpan.FromSeconds(8));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#timeline-note")));
    }

    private static DateOnly? Day(string? day) => day is null ? null : DateOnly.Parse(day, CultureInfo.InvariantCulture);

    private static IEnumerable<string?> Grips(IRenderedComponent<ProjectPage> page, long taskId) =>
        page.FindAll($"#timeline-task-{taskId} [data-timeline-grip]").Select(edge => edge.GetAttribute("data-timeline-grip"));

    /// <summary>Where a task's bar starts and how wide it is, in pixels.</summary>
    private static (int Left, int Width) PlaceOf(IRenderedComponent<ProjectPage> page, long taskId)
    {
        int[] place = page.Find($"#timeline-task-{taskId}").GetAttribute("style")!.Split("; ").Select(part => int.Parse(part.Split(": ")[1].Replace("px", string.Empty))).ToArray();
        return (place[0], place[1]);
    }

    private Task DragAsync(IRenderedComponent<ProjectPage> page, TimelineDrag drag) => page.InvokeAsync(() => _dragging.DragOnTimelineAsync(drag));

    /// <summary>Moves a bar where <paramref name="drop" /> lets it go, then lets it go.</summary>
    private async Task DropAsync(IRenderedComponent<ProjectPage> page, TimelineDrag drop)
    {
        await DragAsync(page, drop with { Stage = TimelineDragStage.Moved });
        await DragAsync(page, drop);
    }

    /// <summary>Has the page read <paramref name="task" />, which someone else changed, in place of the first one.</summary>
    private async Task ChangeMeanwhileAsync(IRenderedComponent<ProjectPage> page, TaskRow task)
    {
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [WORK with { Tasks = [task, .. WORK.Tasks.Skip(1)] }] });
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
    }

    private IReadOnlyList<ChangeDatesForm> Sent() => Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowTimeline()
    {
        Services.GetRequiredService<IUndoOffers>().Offered += KeepOffer;
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }

    private void KeepOffer(object? sender, UndoOffer offer) => _offers.Add(offer);
}
