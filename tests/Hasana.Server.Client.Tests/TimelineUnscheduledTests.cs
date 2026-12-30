using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineUnscheduledTests : ProjectPageContextBase
{
    private const long SKETCH = 20;
    private const long SOMEDAY = 21;
    private const long ASKED = 22;
    private const long PARTY = 23;
    private const long HELD = 24;
    private const long DONE = 25;

    private static readonly DateOnly DUE = new(2026, 12, 10);
    private static readonly DateOnly LANDED = new(2026, 12, 15);
    private static readonly Guid TOKEN = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly SectionView WORK = new(null, null,
    [
        new TaskRow(SKETCH, "Sketch the hero", WorkStatus.InProgress, 0, MONA, DueDate: DUE),
        new TaskRow(SOMEDAY, "Someday", WorkStatus.ToDo, 0, MONA),
        new TaskRow(ASKED, "Frame the page", WorkStatus.ToDo, 0, IsInIntake: true),
        new TaskRow(PARTY, "Launch party", WorkStatus.ToDo, 0, IsMilestone: true),
        new TaskRow(HELD, "Light the set", WorkStatus.ToDo, 0),
        new TaskRow(DONE, "Brief", WorkStatus.Done, 0),
    ]);

    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [WORK],
        DateRights =
        [
            new TaskDateRights(SKETCH, true, true, "Art"),
            new TaskDateRights(SOMEDAY, true, false, "Art"),
            new TaskDateRights(ASKED, true, false, "Art"),
            new TaskDateRights(PARTY, true, false, "Art"),
            new TaskDateRights(HELD, false, false, "Lighting"),
        ],
    };

    private readonly StubBrowserDragging _dragging = new();

    public TimelineUnscheduledTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH);
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult { UndoToken = TOKEN, Due = new DateMove(null, LANDED) });
    }

    [Theory]
    [InlineData("en", "Unscheduled", "No due date", "In intake: dated once the team commits", "No date")]
    [InlineData("ar", "غير مجدولة", "بدون تاريخ استحقاق", "في طلبات الفريق: يُحدَّد تاريخها حين يلتزم الفريق", "بلا تاريخ")]
    public async Task The_panel_lists_the_tasks_the_agenda_does_and_folds_away(string code, string heading, params string[] texts)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();

        Assert.Equal(["Someday", "Frame the page", "Launch party", "Light the set", "Brief"], Names(page, "timeline-unscheduled"));
        Assert.Equal(Names(page, "agenda-unscheduled"), Names(page, "timeline-unscheduled"));
        Assert.Equal([texts[0], texts[1], texts[2], texts[0], texts[0]], page.FindAll("#timeline-unscheduled .agenda-dates").Select(text => text.TextContent.Trim()));
        Assert.Equal(heading, page.Find("#timeline-unscheduled h2").TextContent.Trim());
        Assert.Equal((heading, "5"), (page.Find("#timeline-unscheduled-toggle").FirstChild!.TextContent.Trim(), page.Find("#timeline-unscheduled-toggle .badge").TextContent));
        AssertFitsAPhone(page);

        await page.Find("#timeline-unscheduled-toggle").ClickAsync();

        Assert.Empty(page.FindAll("#timeline-unscheduled"));
        Assert.Equal("false", page.Find("#timeline-unscheduled-toggle").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void With_every_task_dated_there_is_no_panel()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [WORK with { Tasks = [WORK.Tasks[0]] }] });

        Assert.Empty(ShowTimelineKeepingOffers().FindAll("#timeline-unscheduled, #timeline-unscheduled-toggle"));
    }

    [Fact]
    public void Only_tasks_the_reader_may_date_and_the_team_committed_to_are_there_to_drag()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();

        Assert.Equal(["21", "23"], page.FindAll("[data-timeline-unscheduled]:not([data-timeline-fixed])").Select(item => item.GetAttribute("data-timeline-unscheduled")));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_task_dropped_on_a_day_gets_that_Due_date_alone_and_offers_undo(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();

        await ScheduleAsync(page, new TimelineScheduling(SOMEDAY, TimelineDragStage.Moved, null, new TimelinePoint(900, 300)));
        Assert.Equal("Someday", page.Find(".timeline-carried").TextContent.Trim());
        Assert.Empty(page.FindAll("#timeline-landing"));

        await ScheduleAsync(page, new TimelineScheduling(SOMEDAY, TimelineDragStage.Moved, LANDED.DayNumber, new TimelinePoint(500, 300)));
        Assert.Equal(Written(LANDED), page.Find(".timeline-carried-day").TextContent);
        int landing = LeftOf(page.Find("#timeline-landing").GetAttribute("style")!);
        Assert.Equal(LeftOf(page.Find("#timeline-task-20").GetAttribute("style")!) + 5 * 34, landing);
        Assert.Empty(Sent());

        TaskCompletionSource<DateChangeResult> saving = Server.HoldNext<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default));
        Task drop = ScheduleAsync(page, new TimelineScheduling(SOMEDAY, TimelineDragStage.Dropped, LANDED.DayNumber, new TimelinePoint(500, 300)));
        Assert.Empty(page.FindAll(".timeline-carried"));
        Assert.Empty(page.FindAll("#timeline-landing"));
        Assert.Equal($"--x: {landing}px; --w: 34px", page.Find("#timeline-task-21").GetAttribute("style"));
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Sections = [WORK with { Tasks = [WORK.Tasks[0], WORK.Tasks[1] with { DueDate = LANDED }] }] });
        saving.SetResult(new DateChangeResult { UndoToken = TOKEN, Due = new DateMove(null, LANDED) });
        await drop;

        ChangeDatesForm form = Assert.Single(Sent());
        Assert.Equal((SOMEDAY, LANDED, null, true), (form.TaskId, form.Due!.Date, form.Start, form.IsNoticeHeld));
        Assert.Equal(("Someday", TOKEN), (Assert.Single(Offers).TaskName, Offers[0].UndoToken));
        Assert.Equal($"--x: {landing}px; --w: 34px", page.Find("#timeline-task-21").GetAttribute("style"));
        Assert.Empty(page.FindAll("#timeline-landing, #timeline-unscheduled"));
    }

    [Theory]
    [InlineData(TimelineDragStage.Dropped)]
    [InlineData(TimelineDragStage.Cancelled)]
    public async Task A_task_let_go_off_the_calendar_or_given_up_stays_unscheduled(TimelineDragStage end)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();
        await ScheduleAsync(page, new TimelineScheduling(SOMEDAY, TimelineDragStage.Moved, LANDED.DayNumber, new TimelinePoint(500, 300)));

        await ScheduleAsync(page, new TimelineScheduling(SOMEDAY, end, null, new TimelinePoint(900, 300)));

        Assert.Empty(page.FindAll(".timeline-carried, #timeline-landing"));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task A_day_out_of_reach_lands_on_the_last_one_the_chart_shows()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();
        int width = int.Parse(page.Find("#timeline-scroll").GetAttribute("style")!.Split("--timeline-width: ")[1].Split("px")[0]);

        await ScheduleAsync(page, new TimelineScheduling(PARTY, TimelineDragStage.Moved, DateOnly.MaxValue.DayNumber + 9, new TimelinePoint(500, 300)));

        Assert.Equal(width - 34, LeftOf(page.Find("#timeline-landing").GetAttribute("style")!));
    }

    [Theory]
    [InlineData("en", ASKED, "In intake: dated once the team commits")]
    [InlineData("ar", ASKED, "في طلبات الفريق: يُحدَّد تاريخها حين يلتزم الفريق")]
    [InlineData("en", HELD, "Only a lead or Dispatcher of Lighting can change these dates.")]
    [InlineData("en", DONE, "A closed task's dates cannot be changed.")]
    public async Task Trying_to_drag_a_task_that_stays_says_why(string code, long taskId, string words)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();

        await ScheduleAsync(page, new TimelineScheduling(taskId, TimelineDragStage.Refused, null, new TimelinePoint(400, 300)));

        Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
        Assert.Equal("--x: 400px; --y: 300px", page.Find("#timeline-note").GetAttribute("style"));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task A_drop_refused_or_never_taken_says_so_and_leaves_the_task_unscheduled()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();
        TimelineScheduling drop = new(SOMEDAY, TimelineDragStage.Dropped, LANDED.DayNumber, new TimelinePoint(400, 300));

        Server.Fault<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new HttpRequestException("offline"));
        await ScheduleAsync(page, drop);
        Assert.Equal("The dates were not saved. Try again.", page.Find("#timeline-note").TextContent.Trim());

        Server.Refuse<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), Refusal.DueDateNotAllowed);
        await ScheduleAsync(page, drop);
        Assert.Contains("can change the Due date", page.Find(".timeline-refusal [role=alert]").TextContent);

        Assert.Single(page.FindAll("#timeline-unscheduled-task-21"));
        Assert.Empty(page.FindAll("#timeline-landing, #timeline-note"));
        Assert.Empty(Offers);
    }

    [Theory]
    [InlineData("#timeline-unscheduled-task-22")]
    [InlineData("#timeline-unscheduled-task-22 .timeline-task-name")]
    public void A_click_opens_the_task_without_selecting_its_name(string target)
    {
        UseLanguage("en");
        StubBrowserElements elements = new();
        Services.AddSingleton<IBrowserElements>(elements);
        IRenderedComponent<ProjectPage> page = ShowTimelineKeepingOffers();

        page.Find(target).Click();

        Assert.Single(page.FindAll("#task-pane-heading"));
        Assert.Equal("true", page.Find("#timeline-unscheduled-task-22").GetAttribute("aria-current"));
        Assert.Equal(0, elements.Selections);
    }

    private static IEnumerable<string> Names(IRenderedComponent<ProjectPage> page, string listId) => page.FindAll($"#{listId} .timeline-task-name").Select(name => name.TextContent.Trim());

    private static int LeftOf(string style) => int.Parse(style.Split("--x: ")[1].Split("px")[0]);

    private Task ScheduleAsync(IRenderedComponent<ProjectPage> page, TimelineScheduling drag) => page.InvokeAsync(() => _dragging.ScheduleAsync(drag));

    private IReadOnlyList<ChangeDatesForm> Sent() => Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default));
}
