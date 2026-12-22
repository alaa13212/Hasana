using System.Globalization;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineFlagTests : ProjectPageContextBase
{
    private static readonly DateOnly TODAY = DateOnly.FromDateTime(DefaultServerAnswers.POSTED.DateTime);
    private static readonly DateOnly START = new(2026, 12, 1);
    private static readonly DateOnly FINISH = new(2026, 12, 20);
    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with { Dates = new ProjectDates(START, FINISH, FINISH, IsLate: false) };

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubChangeFeed _feed = new();

    public TimelineFlagTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IChangeFeed>(_feed);
        Server.Answer<IProjectService>(service => service.SetDatesAsync(default!, default));
        DefaultServerAnswers.AnswerProject(Server, LAUNCH);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_dragged_date_takes_its_line_along_says_its_day_and_is_saved_where_it_is_dropped(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        int start = LeftOf(page, "timeline-start");
        string width = page.Find("#timeline-scroll").GetAttribute("style")!;

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, 3, default));

        Assert.Equal(start + 3 * 34, LeftOf(page, "timeline-start"));
        Assert.Contains(START.AddDays(3).ToString("d", CultureInfo.CurrentCulture), page.Find(".timeline-flag.is-moving").TextContent);
        Assert.Equal(width, page.Find("#timeline-scroll").GetAttribute("style"));
        Assert.Empty(Sent());

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Dropped, 3, default));

        ProjectDatesForm form = Assert.Single(Sent());
        Assert.Equal((DefaultServerAnswers.LAUNCH, START.AddDays(3), null), (form.ProjectId, form.Start?.Date, form.TargetFinish));
        Assert.Empty(page.FindAll(".is-moving"));
    }

    [Fact]
    public async Task A_dragged_Target_finish_leaves_the_first_one_where_it_was()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        int finish = LeftOf(page, "timeline-target-finish");

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Moved, -4, default));

        Assert.Equal((finish - 4 * 34, finish), (LeftOf(page, "timeline-target-finish"), LeftOf(page, "timeline-first-target-finish")));

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Dropped, -4, default));

        Assert.Equal((null, FINISH.AddDays(-4)), (Assert.Single(Sent()).Start, Sent()[0].TargetFinish?.Date));
    }

    [Theory]
    [InlineData("en", "Start date", "First Target finish")]
    [InlineData("ar", "تاريخ البدء", "أول موعد انتهاء مستهدف")]
    public async Task Names_of_dates_close_together_stand_side_by_side(string code, string start, string first)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Dates = new ProjectDates(START, FINISH, START.AddDays(1), IsLate: false) });
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal([start, first], NamesBeside(page, start));
        Assert.Contains($"--x: {LeftOf(page, "timeline-first-target-finish")}px", page.Find(".timeline-flag-place.is-before").GetAttribute("style"));

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, -1, default));

        Assert.Equal([first], NamesBeside(page, first));
    }

    [Fact]
    public void Names_of_dates_far_apart_stand_each_at_its_own_line()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Dates = new ProjectDates(START, FINISH, START.AddDays(9), IsLate: false) });

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(["Start date"], NamesBeside(page, "Start date"));
    }

    [Theory]
    [InlineData(TimelineDragStage.Cancelled, 5)]
    [InlineData(TimelineDragStage.Dropped, 0)]
    public async Task A_date_given_up_or_let_go_where_it_was_goes_back(TimelineDragStage end, int days)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        int start = LeftOf(page, "timeline-start");
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, 5, default));
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, days, default));

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, end, days, default));

        Assert.Equal(start, LeftOf(page, "timeline-start"));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task A_refused_drop_says_why_and_puts_the_date_back()
    {
        UseLanguage("en");
        Server.Refuse<IProjectService>(service => service.SetDatesAsync(default!, default), Refusal.ProjectStartAfterTargetFinish);
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        int start = LeftOf(page, "timeline-start");

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, 40, default));
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Dropped, 40, default));

        Assert.Contains("The start date cannot be after the Target finish.", page.Find(".timeline-refusal [role=alert]").TextContent);
        Assert.Equal(start, LeftOf(page, "timeline-start"));
    }

    [Theory]
    [InlineData("en", "The dates were not saved. Try again.")]
    [InlineData("ar", "لم تُحفظ التواريخ. حاول مرة أخرى.")]
    public async Task A_drop_the_server_never_took_puts_the_date_back_and_says_it_was_not_saved(string code, string words)
    {
        UseLanguage(code);
        Server.Fault<IProjectService>(service => service.SetDatesAsync(default!, default), new HttpRequestException("offline"));
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        int finish = LeftOf(page, "timeline-target-finish");

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Moved, 4, default));
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Dropped, 4, new TimelinePoint(400, 300)));

        Assert.Equal(words, page.Find("#timeline-note").TextContent.Trim());
        Assert.Equal("--x: 400px; --y: 300px", page.Find("#timeline-note").GetAttribute("style"));
        Assert.Equal(finish, LeftOf(page, "timeline-target-finish"));
        Assert.Empty(page.FindAll(".is-moving, .timeline-refusal"));
    }

    [Theory]
    [InlineData(5, "2026-12-06")]
    [InlineData(0, null)]
    public async Task A_date_changed_by_someone_else_during_its_drag_is_saved_as_drawn_and_left_alone_when_brought_back(int days, string? saved)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, 3, default));

        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Dates = LAUNCH.Dates with { Start = START.AddDays(9) } });
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.Contains(START.AddDays(3).ToString("d", CultureInfo.CurrentCulture), page.Find(".timeline-flag.is-moving").TextContent);
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, days, default));
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Dropped, days, default));

        Assert.Equal(saved is null ? [] : [DateOnly.Parse(saved, CultureInfo.InvariantCulture)], Sent().Select(form => form.Start!.Date!.Value));
        Assert.Equal(START.AddDays(9).ToString("d", CultureInfo.CurrentCulture), page.Find("[data-timeline-flag=Start]").GetAttribute("title"));
        Assert.Empty(page.FindAll(".is-moving"));
    }

    [Theory]
    [InlineData("2026-12-04", 3, true)]
    [InlineData("2026-12-04", 4, false)]
    [InlineData("2026-12-10", -2, false)]
    [InlineData("2026-12-10", -3, true)]
    public async Task A_dragged_Target_finish_is_drawn_late_only_on_a_day_that_has_passed(string from, int days, bool isLate)
    {
        UseLanguage("en");
        DateOnly finish = DateOnly.Parse(from, CultureInfo.InvariantCulture);
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Dates = new ProjectDates(START, finish, finish, IsLate: finish < TODAY) });
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Moved, days, default));

        Assert.Equal(isLate, page.Find("#timeline-target-finish").ClassList.Contains("is-late"));
        Assert.Equal(isLate, page.Find("[data-timeline-flag=TargetFinish]").ClassList.Contains("is-late"));
    }

    [Fact]
    public async Task The_Target_finish_of_a_completed_project_is_never_drawn_late()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { IsCompleted = true });
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Moved, -16, default));

        Assert.False(page.Find("#timeline-target-finish").ClassList.Contains("is-late"));
    }

    [Theory]
    [InlineData("en", false, "Only the lead, Dispatchers and members of the owning team")]
    [InlineData("ar", false, "لا ينشئ مشاريع الفريق المالك ولا يغيّرها إلا قائده")]
    [InlineData("en", true, "This date is too far from today to drag.")]
    [InlineData("ar", true, "هذا التاريخ بعيد عن اليوم فلا يمكن سحبه.")]
    public async Task A_date_the_reader_may_not_move_or_the_chart_does_not_reach_stays_still_and_says_why(string code, bool canEdit, string words)
    {
        UseLanguage(code);
        DateOnly start = canEdit ? new DateOnly(2016, 1, 1) : START;
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { CanEdit = canEdit, Dates = new ProjectDates(start, FINISH, FINISH, IsLate: false) });
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.True(page.Find("[data-timeline-flag=Start]").HasAttribute("data-timeline-fixed"));
        Assert.Equal(!canEdit, page.Find("[data-timeline-flag=TargetFinish]").HasAttribute("data-timeline-fixed"));
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Refused, 1, new TimelinePoint(400, 300)));

        Assert.StartsWith(words, page.Find("#timeline-note").TextContent.Trim());
        Assert.Empty(Sent());
    }

    [Fact]
    public void The_first_Target_finish_is_not_there_to_drag()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, LAUNCH with { Dates = new ProjectDates(START, FINISH, FINISH.AddDays(-9), IsLate: false) });

        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.False(page.Find(".timeline-flag.is-first").HasAttribute("data-timeline-flag"));
    }

    private static IEnumerable<string> NamesBeside(IRenderedComponent<ProjectPage> page, string name) =>
        page.FindAll(".timeline-flag-place").Select(place => place.QuerySelectorAll("bdi:first-child").Select(text => text.TextContent).ToList()).Single(names => names.Contains(name));

    private static int LeftOf(IRenderedComponent<ProjectPage> page, string lineId) => int.Parse(page.Find($"#{lineId}").GetAttribute("style")!.Split("--x: ")[1].Split("px")[0]);

    private Task DragAsync(IRenderedComponent<ProjectPage> page, TimelineFlagDrag drag) => page.InvokeAsync(() => _dragging.DragDateAsync(drag));

    private IReadOnlyList<ProjectDatesForm> Sent() => Server.Sent<IProjectService, ProjectDatesForm>(service => service.SetDatesAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowTimeline()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }
}
