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
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Selecting;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Which rows of a project's List and cards of its Board render again as something on the page changes.</summary>
public sealed partial class RowRenderTests : ProjectPageContextBase
{
    private const long CHANGED = DefaultServerAnswers.SETUP_TASK;
    private const long OTHER = DefaultServerAnswers.REVIEW_TASK;
    private const long SUBTASK = 41;

    /// <summary>The fewest rows with which a list waits for the rights to them.</summary>
    private const int LONG = ListView.MAX_ROWS_SHOWN_AT_ONCE + 1;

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

    private FakeTimeProvider Clock => (FakeTimeProvider)Services.GetRequiredService<TimeProvider>();

    public RowRenderTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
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
    [InlineData(true)]
    [InlineData(false)]
    public async Task Opening_a_long_list_shows_its_first_rows_at_once_and_the_rest_once_with_the_rights_to_them(bool canEdit)
    {
        _canEdit = canEdit;
        _rowCount = LONG;
        TaskCompletionSource<IReadOnlyList<TaskRowRights>> held = HoldRights();
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement(".task-drop-list[aria-busy='true']");
        Assert.Equal(FirstRowIds(), page.FindAll(".task-item").Select(row => row.Id));

        await page.InvokeAsync(() => held.SetResult([_rights with { CanAssign = canEdit, Dates = null }]));

        page.WaitForElement($"#task-{FILLER + LONG - 2}");
        Assert.Equal(canEdit ? 1 : 0, page.FindAll($"#assignee-of-{CHANGED}").Count);
        Assert.Empty(page.FindAll("[aria-busy='true']"));
        Assert.Equal([2, .. Enumerable.Repeat(1, LONG - 1)], page.FindComponents<TaskFlags>().Select(flags => flags.RenderCount));
    }

    [Fact]
    public async Task A_list_whose_rights_are_known_at_once_shows_its_first_rows_with_them_and_the_rest_once_those_are_drawn()
    {
        _rowCount = TaskRowEditing.FIRST_ROWS + 1;
        TaskCompletionSource drawn = new();
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument { Drawn = drawn.Task });
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement($"#assignee-of-{CHANGED}");
        Assert.Equal(FirstRowIds(), page.FindAll(".task-item").Select(row => row.Id));

        await page.InvokeAsync(drawn.SetResult);

        page.WaitForElement($"#task-{FILLER + _rowCount - 2}");
        Assert.Empty(page.FindAll("[aria-busy='true']"));
        Assert.All(page.FindComponents<TaskFlags>(), flags => Assert.Equal(1, flags.RenderCount));
    }

    [Fact]
    public void The_first_rows_of_a_long_list_leave_out_those_folded_away()
    {
        _rowCount = LONG;
        _isFolded = true;
        HoldRights();
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement(".task-drop-list[aria-busy='true']");

        Assert.Equal([$"task-{CHANGED}"], page.FindAll(".task-item").Select(row => row.Id));
    }

    [Fact]
    public async Task A_list_that_is_not_long_shows_its_rows_before_the_rights_to_them()
    {
        _rowCount = LONG - 1;
        TaskCompletionSource<IReadOnlyList<TaskRowRights>> held = HoldRights();
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement($"#task-{CHANGED}");
        Assert.Equal(LONG - 1, page.FindComponents<TaskFlags>().Count);
        Assert.Empty(page.FindAll($"[aria-busy='true'], #assignee-of-{CHANGED}"));

        await AssertRightsRenderTheirRowAsync(page, held);
    }

    [Fact]
    public async Task A_long_list_shows_without_rights_that_are_late_and_renders_with_them_as_they_come()
    {
        _rowCount = LONG;
        TaskCompletionSource<IReadOnlyList<TaskRowRights>> held = HoldRights();
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement(".task-drop-list[aria-busy='true']");

        await WaitOutRightsAsync(page);
        page.WaitForElement($"#task-{FILLER + LONG - 2}");
        Assert.Empty(page.FindAll($"#assignee-of-{CHANGED}"));

        await AssertRightsRenderTheirRowAsync(page, held);
    }

    [Fact]
    public async Task A_long_list_waits_through_one_long_stall_of_the_browser()
    {
        _rowCount = LONG;
        HoldRights();
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement(".task-drop-list[aria-busy='true']");

        await page.InvokeAsync(() => Clock.Advance(TaskRowEditing.WAIT * TaskRowEditing.WAIT_COUNT));

        Assert.Equal(FirstRowIds(), page.FindAll(".task-item").Select(row => row.Id));
    }

    [Fact]
    public void A_long_list_shows_at_once_when_the_rights_cannot_be_read()
    {
        _rowCount = LONG;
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

    private TaskCompletionSource<IReadOnlyList<TaskRowRights>> HoldRights() =>
        Server.HoldNext<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default));

    /// <summary>Answers <paramref name="held" /> with the rights to one task, whose row alone then renders with them.</summary>
    private async Task AssertRightsRenderTheirRowAsync(IRenderedComponent<ProjectPage> page, TaskCompletionSource<IReadOnlyList<TaskRowRights>> held)
    {
        RowRenders renders = new(page);

        await page.InvokeAsync(() => held.SetResult([_rights]));

        page.WaitForElement($"#assignee-of-{CHANGED}");
        Assert.Equal((1, 0), renders.Since());
    }

    /// <summary>Lets the time pass that rows wait for the rights to them.</summary>
    private async Task WaitOutRightsAsync(IRenderedComponent<ProjectPage> page)
    {
        for (int wait = 0; wait < TaskRowEditing.WAIT_COUNT; wait++)
            await page.InvokeAsync(() => Clock.Advance(TaskRowEditing.WAIT));
    }

    private static IEnumerable<string> FirstRowIds() =>
        Enumerable.Range(1, TaskRowEditing.FIRST_ROWS - 2).Select(place => FILLER + place).Prepend(OTHER).Prepend(CHANGED).Select(id => $"task-{id}");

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
