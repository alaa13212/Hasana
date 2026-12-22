using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineFlagTests : ProjectPageContextBase
{
    private static readonly DateOnly START = new(2026, 12, 1);
    private static readonly DateOnly FINISH = new(2026, 12, 20);
    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with { Dates = new ProjectDates(START, FINISH, FINISH, IsLate: false) };

    private readonly StubBrowserDragging _dragging = new();

    public TimelineFlagTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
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

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, 3, 0, 0));

        Assert.Equal(start + 3 * 34, LeftOf(page, "timeline-start"));
        Assert.Contains(START.AddDays(3).ToString("d"), page.Find(".timeline-flag.is-moving").TextContent);
        Assert.Equal(width, page.Find("#timeline-scroll").GetAttribute("style"));
        Assert.Empty(Sent());

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Dropped, 3, 0, 0));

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

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Moved, -4, 0, 0));

        Assert.Equal((finish - 4 * 34, finish), (LeftOf(page, "timeline-target-finish"), LeftOf(page, "timeline-first-target-finish")));

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.TargetFinish, TimelineDragStage.Dropped, -4, 0, 0));

        Assert.Equal((null, FINISH.AddDays(-4)), (Assert.Single(Sent()).Start, Sent()[0].TargetFinish?.Date));
    }

    [Theory]
    [InlineData(TimelineDragStage.Cancelled, 5)]
    [InlineData(TimelineDragStage.Dropped, 0)]
    public async Task A_date_given_up_or_let_go_where_it_was_goes_back(TimelineDragStage end, int days)
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        int start = LeftOf(page, "timeline-start");
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, 5, 0, 0));
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, days, 0, 0));

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, end, days, 0, 0));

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

        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Moved, 40, 0, 0));
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Dropped, 40, 0, 0));

        Assert.Contains("The start date cannot be after the Target finish.", page.Find(".timeline-refusal [role=alert]").TextContent);
        Assert.Equal(start, LeftOf(page, "timeline-start"));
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
        await DragAsync(page, new TimelineFlagDrag(TimelineFlag.Start, TimelineDragStage.Refused, 1, 400, 300));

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

    private static int LeftOf(IRenderedComponent<ProjectPage> page, string lineId) => int.Parse(page.Find($"#{lineId}").GetAttribute("style")!.Split("--x: ")[1].Split("px")[0]);

    private Task DragAsync(IRenderedComponent<ProjectPage> page, TimelineFlagDrag drag) => page.InvokeAsync(() => _dragging.DragDateAsync(drag));

    private IReadOnlyList<ProjectDatesForm> Sent() => Server.Sent<IProjectService, ProjectDatesForm>(service => service.SetDatesAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowTimeline()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }
}
