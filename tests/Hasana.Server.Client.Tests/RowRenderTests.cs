using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Selecting;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Which rows of a project's List and cards of its Board render again as something on the page changes.</summary>
public sealed partial class RowRenderTests : ProjectPageContextBase
{
    private const long CHANGED = DefaultServerAnswers.SETUP_TASK;
    private const long OTHER = DefaultServerAnswers.REVIEW_TASK;
    private const long SUBTASK = 41;

    /// <summary>How many tasks a project has that is not drawn all at once.</summary>
    private const int LONG = 1000;

    /// <summary>What the ids of the tasks that only fill a list follow.</summary>
    private const long FILLER = 100_000;

    private static readonly DateOnly DUE = new(2026, 12, 10);
    private static readonly DateOnly NEXT_YEAR = new(2027, 7, 5);
    private static readonly DateTimeOffset IN_JUNE = new(2027, 6, 5, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A change of each property a task's row holds, by the property's name.</summary>
    private static readonly Dictionary<string, Func<TaskRow, TaskRow>> CHANGES = new()
    {
        [nameof(TaskRow.Name)] = task => task with { Name = "Set up two rigs" },
        [nameof(TaskRow.Status)] = task => task with { Status = WorkStatus.Done },
        [nameof(TaskRow.SubtaskCount)] = task => task with { SubtaskCount = 5 },
        [nameof(TaskRow.Assignee)] = task => task with { Assignee = task.Assignee! with { Name = "Mona Al-Harbi" } },
        [nameof(TaskRow.IsReviewed)] = task => task with { IsReviewed = true },
        [nameof(TaskRow.IsToReassign)] = task => task with { IsToReassign = true },
        [nameof(TaskRow.DueDate)] = task => task with { DueDate = DUE.AddDays(1) },
        [nameof(TaskRow.OriginalDueDate)] = task => task with { OriginalDueDate = DUE.AddDays(-1) },
        [nameof(TaskRow.PushCount)] = task => task with { PushCount = 1 },
        [nameof(TaskRow.ShiftPushCount)] = task => task with { ShiftPushCount = 1 },
        [nameof(TaskRow.IsLate)] = task => task with { IsLate = true },
        [nameof(TaskRow.IsPaused)] = task => task with { IsPaused = true },
        [nameof(TaskRow.StatusName)] = task => task with { StatusName = "Art review" },
        [nameof(TaskRow.StartDate)] = task => task with { StartDate = DUE.AddDays(-3) },
        [nameof(TaskRow.OpenBlockingCount)] = task => task with { OpenBlockingCount = 1 },
        [nameof(TaskRow.IsMilestone)] = task => task with { IsMilestone = true },
        [nameof(TaskRow.IsInIntake)] = task => task with { IsInIntake = true },
        [nameof(TaskRow.AssigneeTeamName)] = task => task with { AssigneeTeamName = "Art" },
        [nameof(TaskRow.CreatedAt)] = task => task with { CreatedAt = IN_JUNE },
        [nameof(TaskRow.ClosedAt)] = task => task with { ClosedAt = IN_JUNE },
        [nameof(TaskRow.Expected)] = task => task with { Expected = new ExpectedProgress(1, 3) },
        [nameof(TaskRow.ReviewProgress)] = task => task with { ReviewProgress = new ReviewProgress(1, 2) },
        [nameof(TaskRow.IsYourMove)] = task => task with { IsYourMove = true },
        [nameof(TaskRow.Likes)] = task => task with { Likes = new LikesView(["Huda Karim", "Mona Al-Saud"], true) },
        [nameof(TaskRow.Facets)] = task => task.Showing(new TaskRowFacets([new TagSummary(1, "Bug", TagColour.Red)], [])),
    };

    /// <summary>The changes of a task's row, each in the List and on the Board.</summary>
    public static readonly MatrixTheoryData<string, bool> TASK_CHANGES = new(CHANGES.Keys, [false, true]);

    /// <summary>Whether the page is the Board, not the List.</summary>
    public static readonly TheoryData<bool> LAYOUTS = [false, true];

    private readonly StubChangeFeed _feed = new();

    private bool _canEdit = true;
    private bool _isFolded;
    private int _rowCount = 2;
    private TaskRowRights _rights = new(CHANGED, true, new TaskDateRights(CHANGED, true, true, "Design"));
    private Func<TaskRow, TaskRow> _change = task => task;

    private StubBrowserElements Elements { get; } = new();

    private StubBrowserDocument Document { get; } = new();

    private FakeTimeProvider Clock => (FakeTimeProvider)Services.GetRequiredService<TimeProvider>();

    public RowRenderTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserElements>(Elements);
        Services.AddSingleton<IBrowserDocument>(Document);
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), Project);
        Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default),
            () => [_rights with { }, new TaskRowRights(OTHER, true, new TaskDateRights(OTHER, true, true, "Design"))]);
        Server.Answer<ITaskService, long, TaskDetail>(service => service.GetTaskAsync(0, default), id => DefaultServerAnswers.SETUP_TASK_DETAIL with
        {
            Id = id,
            SubtaskSections = [new SectionView(null, null, [new TaskRow(SUBTASK, "Skeleton", WorkStatus.ToDo, 0)])],
        });
    }

    [Fact]
    public void Every_property_of_a_tasks_row_has_a_change_to_test() =>
        Assert.Equal(typeof(TaskRow).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Where(name => name is not (nameof(TaskRow.Id) or nameof(TaskRow.IsBeingAdded))).Order(), CHANGES.Keys.Order());

    [Theory]
    [MemberData(nameof(TASK_CHANGES))]
    public async Task A_change_of_one_task_renders_its_row_alone_and_as_a_new_page_shows_it(string property, bool isBoard)
    {
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        _change = CHANGES[property];
        await ReadAgainAsync(page);

        Assert.Equal((1, 0), renders.Since());
        string shown = MarkupOf(page, isBoard);
        Assert.Equal(MarkupOf(ShowRows(isBoard), isBoard), shown);
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Reading_the_same_project_again_renders_no_row(bool isBoard)
    {
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        await ReadAgainAsync(page);

        Assert.Equal((0, 0), renders.Since());
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Ticking_a_task_renders_its_row_alone(bool isBoard)
    {
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        _change = task => task with { Status = WorkStatus.Done };
        await page.Find($"#{RowId(isBoard)} .check-circle").ClickAsync();
        await ReadAgainAsync(page);

        Assert.Equal((1, 0), renders.Since());
        Assert.Equal("Done", page.Find($"#{RowId(isBoard)} .check-circle").GetAttribute("data-status"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Opening_and_closing_a_task_marks_its_row_and_renders_none(bool isBoard)
    {
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        await page.Find($"#{RowId(isBoard)}").ClickAsync();
        page.WaitForElement("#task-pane");
        Assert.Contains(isBoard ? "board-card-open" : "task-row-open", page.Find($"#{RowId(isBoard)}").ClassList);

        await page.InvokeAsync(() => page.FindComponent<OpenTaskPane>().Instance.OnClose.InvokeAsync());
        Assert.DoesNotContain(isBoard ? "board-card-open" : "task-row-open", page.Find($"#{RowId(isBoard)}").ClassList);
        Assert.Equal((0, 0), renders.Since());
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Another_right_to_the_project_renders_every_row(bool isBoard)
    {
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        _canEdit = false;
        await ReadAgainAsync(page);

        Assert.Equal((1, 1), renders.Since());
        Assert.All(page.FindAll(".check-circle"), check => Assert.True(check.HasAttribute("aria-disabled")));
        Assert.Empty(page.FindAll(".task-lane .drag-handle"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task A_new_day_renders_every_row_as_the_page_reads_again_and_writes_dates_that_came_near_without_their_year(bool isBoard)
    {
        _change = task => task with { DueDate = NEXT_YEAR };
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        Assert.Contains("5 Jul 2027", page.Find($"#{RowId(isBoard)}").TextContent);
        RowRenders renders = new(page);

        Clock.SetUtcNow(IN_JUNE);
        await ReadAgainAsync(page);

        Assert.Equal((1, 1), renders.Since());
        Assert.Contains("5 Jul", page.Find($"#{RowId(isBoard)}").TextContent);
        Assert.DoesNotContain("2027", page.Find($"#{RowId(isBoard)}").TextContent);
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Another_calendar_of_the_organisation_reaches_the_dates_of_every_row(bool isBoard)
    {
        _change = task => task with { DueDate = NEXT_YEAR };
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        FakeTimeProvider clock = new(IN_JUNE);

        await page.InvokeAsync(() => Services.GetRequiredService<IOrganisationCalendar>().Cascade
            .NotifyChangedAsync(new WorkingCalendar(new CalendarSettings([DayOfWeek.Sunday], "Asia/Riyadh"), clock)));

        page.WaitForAssertion(() => Assert.DoesNotContain("2027", page.Find($"#{RowId(isBoard)}").TextContent));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public void What_is_dragged_stands_in_its_list_itself_around_what_renders_alone(bool isBoard)
    {
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);

        IReadOnlyList<IRenderedComponent<RenderedOnChange<TaskRowInputs>>> contents = page.FindComponents<RenderedOnChange<TaskRowInputs>>();

        Assert.Equal(2, contents.Count);
        Assert.All(contents, content => Assert.Empty(content.FindAll("[data-drag-id]")));
    }

    [Fact]
    public async Task Other_rights_to_a_task_render_its_row_alone()
    {
        IRenderedComponent<ProjectPage> page = ShowRows(false);
        RowRenders renders = new(page);

        _rights = _rights with { CanAssign = false };
        await ReadAgainAsync(page);
        Assert.Equal((1, 0), renders.Since());
        Assert.Empty(page.FindAll($"#assignee-of-{CHANGED}"));

        _rights = _rights with { Dates = _rights.Dates! with { CanChange = false } };
        await ReadAgainAsync(page);
        Assert.Equal((2, 0), renders.Since());
        Assert.Empty(page.FindAll($"#due-of-{CHANGED}"));

        _rights = _rights with { Dates = _rights.Dates! with { Stakes = new TaskDateStakes { HasRepeat = true } } };
        await ReadAgainAsync(page);
        Assert.Equal((3, 0), renders.Since());
        Assert.NotEmpty(page.FindAll($"#due-of-{OTHER}"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task A_long_list_or_column_draws_its_first_rows_and_the_rest_as_it_comes_near_each_once(bool isBoard)
    {
        _rowCount = LONG;
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        int first = DrawnRows(page);
        Assert.InRange(first, 1, 60);
        Assert.Contains($"{LONG - first:N0}", page.Find(".rows-left").TextContent);

        await NearAsync(page);
        Assert.Equal(first + FirstRows.STEP, DrawnRows(page));

        while (page.FindAll(".rows-left").Count > 0)
            await NearAsync(page);

        Assert.Equal(LONG, DrawnRows(page));
        Assert.Empty(Elements.Nearing);
        Assert.All(page.FindComponents<TaskFlags>().TakeLast(100), flags => Assert.Equal(1, flags.RenderCount));
    }

    [Fact]
    public void The_first_rows_of_a_long_list_leave_out_those_folded_away()
    {
        _rowCount = LONG;
        _isFolded = true;
        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForElement(".rows-left");
        Assert.Equal([$"task-{CHANGED}"], page.FindAll(".task-item").Select(row => row.Id));

        page.Find($"#section-fold-{DefaultServerAnswers.SECTION}").Click();
        Assert.Equal(FirstRows.STEP, DrawnRows(page));
    }

    [Fact]
    public async Task Show_more_draws_more_rows_and_moves_focus_to_the_first_of_them()
    {
        _rowCount = LONG;
        IRenderedComponent<ProjectPage> page = Show();
        string list = $"tasks-{DefaultServerAnswers.SECTION}";

        await page.WaitForElement($"#{list}-more").ClickAsync();

        Assert.Equal(2 * FirstRows.STEP, DrawnRows(page));
        Assert.Equal([(list, FirstRows.STEP - 1)], Elements.FocusedRows);
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Moving_on_from_an_open_task_that_is_not_drawn_draws_down_to_the_next_a_few_rows_at_a_time(bool isBoard)
    {
        _rowCount = LONG;
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        int first = DrawnRows(page);
        long openId = FILLER + 200;
        await page.InvokeAsync(() => page.FindComponent<RowHighlight>().Instance.GoToAsync("none"));
        await page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo($"{(isBoard ? ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH) + "&" : ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) + "?")}{ProjectLink.TASK_QUERY}={openId}"));
        TaskCompletionSource drawn = new();
        Document.Drawn = drawn.Task;

        Task step = page.InvokeAsync(() => page.FindComponent<RowHighlight>().Instance.StepAsync(false));
        Assert.Equal(first + FirstRows.STEP, DrawnRows(page));

        Document.Drawn = Task.CompletedTask;
        await page.InvokeAsync(drawn.SetResult);
        await step;

        Assert.Single(page.FindAll($"#{(isBoard ? "board-" : null)}task-{openId + 1}"));
        Assert.True(DrawnRows(page) < LONG);
    }

    [Fact]
    public async Task A_row_moved_with_the_keys_to_where_no_row_is_drawn_yet_is_drawn_there()
    {
        _rowCount = LONG;
        IRenderedComponent<ProjectPage> page = ShowRows(false);
        TaskRow last = page.FindComponents<RowsInView<TaskRow>>().Single(list => list.Instance.ListId == $"tasks-{DefaultServerAnswers.SECTION}").Instance.Items[FirstRows.STEP - 2];

        await page.Find($"#task-handle-{last.Id}").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        page.WaitForElement($"#task-handle-{last.Id}");
        Assert.Equal($"task-handle-{last.Id}", Elements.Focused[^1]);
    }

    [Fact]
    public async Task Every_row_is_selected_drawn_or_not()
    {
        _rowCount = LONG;
        IRenderedComponent<ProjectPage> page = ShowRows(false);

        await page.InvokeAsync(() => Services.GetRequiredService<ISelection>().Toggle(new RowPick($"task-{FILLER + LONG - 2}", null)));
        await NearAsync(page);

        Assert.Equal([FILLER + LONG - 2], Services.GetRequiredService<ISelection>().TaskIds);
    }

    [Fact]
    public async Task Nothing_more_is_drawn_once_the_page_is_left()
    {
        _rowCount = LONG;
        IRenderedComponent<ProjectPage> page = ShowRows(false);
        Func<Task> neared = Elements.Nearing[0];

        await DisposeComponentsAsync();
        await neared();

        Assert.Empty(Elements.Nearing);
    }

    [Fact]
    public async Task The_rights_to_the_rows_render_those_drawn_as_they_come()
    {
        _rowCount = LONG;
        TaskCompletionSource<IReadOnlyList<TaskRowRights>> held = Server.HoldNext<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default));
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement($"#task-{CHANGED}");
        Assert.Empty(page.FindAll($"#assignee-of-{CHANGED}"));
        RowRenders renders = new(page);

        await page.InvokeAsync(() => held.SetResult([_rights]));

        page.WaitForElement($"#assignee-of-{CHANGED}");
        Assert.Equal((1, 0), renders.Since());
    }

    [Fact]
    public void Rows_show_when_the_rights_to_them_cannot_be_read()
    {
        Server.Fault<ITaskService>(service => service.GetRowRightsAsync(default!, default), new RefusedException(Refusal.NoConnection));

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForElement($"#task-{CHANGED}");
        Assert.Empty(page.FindAll($"#assignee-of-{CHANGED}"));
    }

    [Fact]
    public async Task Unfolding_a_tasks_subtasks_renders_its_row_alone_and_they_follow_the_project_and_the_open_task()
    {
        IRenderedComponent<ProjectPage> page = ShowRows(false);
        RowRenders renders = new(page);

        await page.Find($"#task-expand-{CHANGED}").ClickAsync();
        page.WaitForElement($"#task-{SUBTASK}");
        Assert.Equal((1, 0), renders.Since());

        int reads = SubtaskReads();
        await ReadAgainAsync(page);
        Assert.Equal((2, 0), renders.Since());
        Assert.Equal(reads + 1, SubtaskReads());

        await page.Find($"#task-{SUBTASK}").ClickAsync();
        page.WaitForAssertion(() => Assert.Contains("task-row-open", page.Find($"#task-{SUBTASK}").ClassList));
        Assert.Equal((3, 0), renders.Since());

        await page.Find($"#task-expand-{CHANGED}").ClickAsync();
        Assert.Empty(page.FindAll($"#task-{SUBTASK}"));
        Assert.Equal((4, 0), renders.Since());
    }

    [Fact]
    public async Task Folding_a_section_renders_no_row()
    {
        IRenderedComponent<ProjectPage> page = ShowRows(false);
        RowRenders renders = new(page);

        await page.Find($"#section-fold-{DefaultServerAnswers.SECTION}").ClickAsync();
        await ReadAgainAsync(page);

        Assert.True(page.Find($"[data-drag-id='{DefaultServerAnswers.SECTION}'] > div[hidden]").HasAttribute("hidden"));
        Assert.Equal((0, 0), renders.Since());
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Selecting_a_task_renders_no_row(bool isBoard)
    {
        IRenderedComponent<ProjectPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        await page.InvokeAsync(() => Services.GetRequiredService<ISelection>().Toggle(new RowPick(RowId(isBoard), null)));

        Assert.Equal([CHANGED], Services.GetRequiredService<ISelection>().TaskIds);
        Assert.Equal((0, 0), renders.Since());
    }

    [Fact]
    public async Task An_open_date_picker_stays_open_as_another_task_changes()
    {
        IRenderedComponent<ProjectPage> page = ShowRows(false);
        await page.Find($"#due-of-{OTHER}").ClickAsync();
        RowRenders renders = new(page);

        _change = CHANGES[nameof(TaskRow.Name)];
        await ReadAgainAsync(page);

        Assert.Single(page.FindAll(".date-menu"));
        Assert.Equal((1, 0), renders.Since());
    }

    [GeneratedRegex(" blazor:[^=]+=\"[^\"]*\"")]
    private static partial Regex HandlerIds();

    private static string RowId(bool isBoard) => isBoard ? $"board-task-{CHANGED}" : $"task-{CHANGED}";

    private static string MarkupOf(IRenderedComponent<ProjectPage> page, bool isBoard) => HandlerIds().Replace(page.Find($"#{RowId(isBoard)}").OuterHtml, string.Empty);

    private static int DrawnRows(IRenderedComponent<ProjectPage> page) => page.FindAll(".task-item, .board-card").Count;

    /// <summary>Has the first rows not drawn yet come near the window.</summary>
    private Task NearAsync(IRenderedComponent<ProjectPage> page) => page.InvokeAsync(() => Elements.Nearing[0]());

    private int SubtaskReads() => Server.Sent<ITaskService, long>(service => service.GetTaskAsync(0, default)).Count(id => id == CHANGED);

    /// <summary>The project as a new read of it answers, sharing no list with the read before.</summary>
    private ProjectDetail Project()
    {
        TaskRow changed = new(CHANGED, "Set up the rig", WorkStatus.InProgress, 2, MONA with { }, DueDate: DUE, OriginalDueDate: DUE) { Likes = new LikesView(["Huda Karim"], false) };
        TaskRow other = new(OTHER, "Review shots", WorkStatus.ToDo, 1, MONA with { }, DueDate: DUE, OriginalDueDate: DUE) { Likes = new LikesView(["Mona Al-Saud"], true) };
        IEnumerable<TaskRow> fillers = Enumerable.Range(1, _rowCount - 2).Select(place => new TaskRow(FILLER + place, $"Shot {place}", WorkStatus.ToDo, 0));
        return DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = _canEdit, FoldedSectionIds = _isFolded ? [DefaultServerAnswers.SECTION] : [], Sections = [new SectionView(null, null, [_change(changed)]), new SectionView(DefaultServerAnswers.SECTION, "Polish", [other, .. fillers])] };
    }

    private IRenderedComponent<ProjectPage> ShowRows(bool isBoard)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(isBoard ? ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH) : ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement(isBoard ? $"#{RowId(true)}" : $"#assignee-of-{OTHER}");
        return page;
    }

    /// <summary>Has the page read its project again, as a live update does.</summary>
    private Task ReadAgainAsync(IRenderedComponent<ProjectPage> page) =>
        page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

    /// <summary>How often the rows of the two tasks rendered since this was made, counted by the marks after its name, which render with the row alone.</summary>
    private sealed class RowRenders(IRenderedComponent<ProjectPage> page)
    {
        private readonly Counted _changed = new(page, CHANGED);
        private readonly Counted _other = new(page, OTHER);

        public (int Changed, int Other) Since() => (_changed.Since(), _other.Since());

        private sealed class Counted(IRenderedComponent<ProjectPage> page, long taskId)
        {
            private readonly int _before = RowMarks.Of(page, taskId).RenderCount;

            public int Since() => RowMarks.Of(page, taskId).RenderCount - _before;
        }
    }
}
