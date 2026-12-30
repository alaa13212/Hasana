using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What Shortcuts, a Selection and dragging do in a List whose rows are not all drawn.</summary>
public sealed class LargeListTests : ProjectPageContextBase
{
    private const long SECTION = DefaultServerAnswers.SECTION;
    private const int COUNT = 60;

    /// <summary>The last row drawn at once.</summary>
    private const long LAST_DRAWN = FirstRows.STEP;

    /// <summary>What the ids of the tasks in the section follow; those before it are numbered from 1.</summary>
    private const long IN_SECTION = 1000;

    private const long SUBTASK = 500;

    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserDocument _document = new();
    private readonly StubBrowserShortcuts _keyboard = new();
    private readonly StubBrowserSelecting _mouse = new();
    private readonly StubBrowserDragging _dragging = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public LargeListTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDocument>(_document);
        Services.AddSingleton<IBrowserShortcuts>(_keyboard);
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, RowsAfter(0)), new SectionView(SECTION, "Polish", RowsAfter(IN_SECTION))],
        });
        Server.Answer<ITaskService, long, TaskDetail>(service => service.GetTaskAsync(0, default), id => DefaultServerAnswers.SETUP_TASK_DETAIL with
        {
            Id = id,
            SubtaskSections = [new SectionView(null, null, [new TaskRow(SUBTASK, "Skeleton", WorkStatus.ToDo, 0)])],
        });
    }

    [Fact]
    public async Task A_step_to_a_row_not_drawn_yet_ends_with_the_page()
    {
        Navigation.NavigateTo(ListPath(LAST_DRAWN));
        IRenderedComponent<CascadingValue<string>> app = Render<CascadingValue<string>>(parameters => parameters
            .Add(value => value.Value, string.Empty)
            .AddChildContent<ProjectPage>(page => page.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH)));
        app.WaitForElement($"#task-{LAST_DRAWN}");
        (Task step, TaskCompletionSource drawn) = BeginStep(app.FindComponent<ProjectPage>());

        app.Render(parameters => parameters.Add(value => value.Value, string.Empty).Add(value => value.ChildContent, "Goals"));
        Navigation.NavigateTo("/goals");
        await _keyboard.HighlightAsync("goal-1", false);
        await app.InvokeAsync(drawn.SetResult);
        await step;

        Assert.EndsWith("/goals", Navigation.Uri, StringComparison.Ordinal);
        Assert.Equal("goal-1", _keyboard.Highlighted);
    }

    [Fact]
    public async Task A_step_to_a_row_not_drawn_yet_gives_way_to_the_steps_after_it()
    {
        IRenderedComponent<ProjectPage> page = ShowList(LAST_DRAWN);
        (Task step, TaskCompletionSource drawn) = BeginStep(page);

        await StepAsync(page, true);
        await StepAsync(page, true);
        await page.InvokeAsync(drawn.SetResult);
        await step;

        Assert.EndsWith($"{ProjectLink.TASK_QUERY}={LAST_DRAWN - 1}", Navigation.Uri, StringComparison.Ordinal);
        Assert.Equal($"task-{LAST_DRAWN - 1}", _keyboard.Highlighted);
    }

    [Fact]
    public async Task A_highlight_taken_off_while_its_row_is_drawn_stays_off()
    {
        IRenderedComponent<ProjectPage> page = ShowList();
        await _mouse.ToggleAsync($"task-{LAST_DRAWN}");
        TaskCompletionSource drawn = new();
        _document.Drawn = drawn.Task;
        Task select = page.InvokeAsync(() => page.FindComponent<RowHighlight>().Instance.SelectAsync(false));

        await page.Find("#selection-clear").ClickAsync();
        await page.InvokeAsync(drawn.SetResult);
        await select;

        Assert.Null(_keyboard.Highlighted);
    }

    [Fact]
    public async Task A_step_up_to_a_subtask_of_a_task_no_longer_drawn_draws_both_at_once()
    {
        IRenderedComponent<ProjectPage> page = ShowList();
        await page.InvokeAsync(_elements.NearAllAsync);
        await page.Find($"#task-expand-{COUNT}").ClickAsync();
        page.WaitForElement($"#task-{SUBTASK}");
        await page.InvokeAsync(() => Navigation.NavigateTo(ListPath(IN_SECTION + 1).WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late)))));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#task-{COUNT}")));
        Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));

        await StepAsync(page, true);

        Assert.Single(page.FindAll($"#task-{COUNT} #task-{SUBTASK}"));
        Assert.Equal($"task-{SUBTASK}", _keyboard.Highlighted);
    }

    [Theory]
    [InlineData(FirstRows.STEP, LAST_DRAWN + 1)]
    [InlineData(FirstRows.STEP - 1, LAST_DRAWN)]
    public async Task A_task_dropped_beside_the_rows_not_drawn_yet_lands_before_the_row_below_it_drawn_or_not(int position, long below)
    {
        IRenderedComponent<ProjectPage> page = ShowList();

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(5, null, position)));

        MoveTaskForm sent = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
        Assert.Equal((5L, (long?)null, (long?)below, false), (sent.TaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour));
    }

    [Fact]
    public async Task A_range_reaches_over_rows_not_drawn_yet_and_a_change_is_sent_for_all_of_them()
    {
        IRenderedComponent<ProjectPage> page = ShowList();
        await _mouse.ToggleAsync("task-15");

        await _mouse.ExtendToAsync($"task-{IN_SECTION + 3}");
        long[] range = [.. Ids(0).Skip(14), .. Ids(IN_SECTION).Take(3)];
        Assert.Equal(range.Select(id => $"task-{id}"), _mouse.SelectedIds);
        await page.Find("#selection-complete").ClickAsync();

        Assert.Equal(range, Assert.Single(Server.Sent<ISelectionService, SelectionStatusForm>(service => service.SetStatusAsync(default!, default))).TaskIds);
    }

    [Fact]
    public async Task Selecting_all_of_a_section_takes_its_rows_not_drawn_yet()
    {
        IRenderedComponent<ProjectPage> page = ShowList();
        Assert.Empty(page.FindAll($"#tasks-{SECTION} .task-item"));

        await page.Find($"#select-{SECTION}-button").ClickAsync();
        await page.Find($"#select-{SECTION}-select").ClickAsync();

        Assert.Equal(Ids(IN_SECTION).Select(id => $"task-{id}"), _mouse.SelectedIds);
    }

    [Fact]
    public void Each_row_tells_its_place_among_all_rows_of_its_section()
    {
        IRenderedComponent<ProjectPage> page = ShowList();

        Assert.Equal(Enumerable.Range(1, FirstRows.STEP).Select(place => (place.ToInvariantString(), COUNT.ToInvariantString())),
            page.FindAll(".task-item").Select(row => (row.GetAttribute("aria-posinset")!, row.GetAttribute("aria-setsize")!)));
    }

    private static IEnumerable<long> Ids(long before) => Enumerable.Range(1, COUNT).Select(place => before + place);

    /// <summary>The tasks numbered after <paramref name="before" />, the last of them with a subtask.</summary>
    private static List<TaskRow> RowsAfter(long before) => Ids(before).Select(id => new TaskRow(id, $"Shot {id}", WorkStatus.ToDo, id == COUNT ? 1 : 0)).ToList();

    /// <summary>The address of the List, with the task with <paramref name="openId" /> open when there is one.</summary>
    private static string ListPath(long? openId) => ProjectLink.PathOf(DefaultServerAnswers.LAUNCH).WithQuery(ProjectLink.TASK_QUERY, openId?.ToInvariantString());

    /// <summary>Shows the List, with a task open when <paramref name="openId" /> names one.</summary>
    private IRenderedComponent<ProjectPage> ShowList(long? openId = null)
    {
        Navigation.NavigateTo(ListPath(openId));
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement($"#task-{LAST_DRAWN}");
        return page;
    }

    private static Task StepAsync(IRenderedComponent<ProjectPage> page, bool isUp) => page.InvokeAsync(() => page.FindComponent<RowHighlight>().Instance.StepAsync(isUp));

    /// <summary>Steps down to a row not drawn yet, which the browser draws once the source returned is completed.</summary>
    private (Task Step, TaskCompletionSource Drawn) BeginStep(IRenderedComponent<ProjectPage> page)
    {
        TaskCompletionSource drawn = new();
        _document.Drawn = drawn.Task;
        Task step = StepAsync(page, false);
        Assert.False(step.IsCompleted);
        return (step, drawn);
    }
}
