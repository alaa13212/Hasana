using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Timelines;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Timeline of a project with a thousand tasks draws at once and as more of it comes near the window.</summary>
public sealed class LargeTimelineTests : ProjectPageContextBase
{
    private const int COUNT = 1000;
    private const int DAYS = 100;

    private static readonly DateOnly TODAY = DateOnly.FromDateTime(DefaultServerAnswers.POSTED.UtcDateTime);

    private readonly StubBrowserElements _elements = new();
    private long _changedId;

    public LargeTimelineTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), Project);
    }

    [Fact]
    public async Task The_chart_and_its_grid_each_draw_a_block_of_rows_at_once_and_another_as_it_comes_near()
    {
        IRenderedComponent<ProjectPage> page = ShowTimeline();

        Assert.Equal(TimelineBlock.SIZE - 1, page.FindAll("[data-timeline-task]").Count);
        Assert.Equal(TimelineBlock.SIZE - 1, page.FindAll("[id^='timeline-grid-task-']").Count);
        Assert.Equal((COUNT + 2).ToInvariantString(), page.Find("#timeline-grid").GetAttribute("aria-rowcount"));
        IReadOnlyList<IRenderedComponent<TimelineBlock>> blocks = page.FindComponents<TimelineBlock>();
        Assert.Equal(102, blocks.Count);

        IRenderedComponent<WhenNeared> last = blocks[^1].FindComponent<WhenNeared>();
        Assert.Contains($"--top: {COUNT / TimelineBlock.SIZE * TimelineBlock.SIZE * TimelineRow.HEIGHT}px", last.Find(".timeline-rows-left").GetAttribute("style"));
        await page.InvokeAsync(last.Instance.OnNeared);

        Assert.Single(page.FindAll($"#timeline-task-{COUNT}"));
        Assert.Equal(TimelineBlock.SIZE, page.FindAll("[data-timeline-task]").Count);
    }

    [Fact]
    public async Task A_change_of_one_task_renders_its_bar_alone()
    {
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        IReadOnlyList<IRenderedComponent<TimelineBar>> bars = page.FindComponents<TimelineBar>();
        int[] before = bars.Select(bar => bar.RenderCount).ToArray();

        _changedId = 3;
        await page.InvokeAsync(() => page.FindComponent<Timeline>().Instance.OnChanged.InvokeAsync());

        page.WaitForAssertion(() => Assert.Contains("Changed", page.Find("#timeline-task-3").TextContent));
        Assert.Equal([2], bars.Select((bar, place) => (bar, place)).Where(each => each.bar.RenderCount > before[each.place]).Select(each => each.place));
    }

    [Fact]
    public void The_agenda_draws_its_first_rows_from_the_week_it_opens_on()
    {
        IRenderedComponent<ProjectPage> page = ShowTimeline();
        string opening = page.Find("#timeline-agenda").GetAttribute("data-opens-on")!;

        Assert.Equal(RowsInView<object>.STEP, page.FindAll($"#{opening} .agenda-task").Count);
        Assert.Equal(RowsInView<object>.STEP, page.FindAll("#timeline-agenda .agenda-task").Count);
        Assert.NotEmpty(page.FindAll("#timeline-agenda .rows-left"));
    }

    private IRenderedComponent<ProjectPage> ShowTimeline()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement("#timeline-task-1");
        return page;
    }

    private ProjectDetail Project() => DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [new SectionView(5, "Polish", Enumerable.Range(1, COUNT).Select(id => new TaskRow(id, id == _changedId ? "Changed" : $"Shot {id}", WorkStatus.ToDo, 0, DueDate: TODAY.AddDays(id % DAYS - DAYS / 2))).ToList())],
    };
}
