using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Selecting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Which rows of My Tasks' list and cards of its board render again as something on the page changes.</summary>
public sealed partial class MyTaskRowRenderTests : LocalisedContextBase
{
    private const long ME = 1;
    private const long CHANGED = 11;
    private const long OTHER = 12;
    private const long LAST = 13;
    private const long WAITING = 21;
    private const long SECTION = 5;

    private static readonly DateOnly DUE = new(2026, 12, 10);
    private static readonly DateOnly NEXT_YEAR = new(2027, 7, 5);

    /// <summary>A change of each property a row of My Tasks holds, by the property's name.</summary>
    private static readonly Dictionary<string, Func<MyTaskRow, MyTaskRow>> CHANGES = new()
    {
        [nameof(MyTaskRow.Task)] = row => row with { Task = row.Task with { Name = "Rig two capes", DueDate = DUE.AddDays(1), Status = WorkStatus.InProgress } },
        [nameof(MyTaskRow.ProjectId)] = row => row with { ProjectId = 9 },
        [nameof(MyTaskRow.ProjectName)] = row => row with { ProjectName = "Autumn release" },
        [nameof(MyTaskRow.IsAssigned)] = row => row with { IsAssigned = false },
        [nameof(MyTaskRow.CanChange)] = row => row with { CanChange = !row.CanChange },
        [nameof(MyTaskRow.IsBack)] = row => row with { IsBack = true },
        [nameof(MyTaskRow.Owed)] = row => row with { Owed = [new OwedOfKind(OwedKind.Review, 2, DUE)] },
        [nameof(MyTaskRow.WaitsOn)] = row => row with { WaitsOn = [new WaitedOn("Huda Karim")] },
    };

    /// <summary>The changes of a row, each in the list and on the board.</summary>
    public static readonly MatrixTheoryData<string, bool> ROW_CHANGES = new(CHANGES.Keys, [false, true]);

    /// <summary>Whether the page is the board, not the list.</summary>
    public static readonly TheoryData<bool> LAYOUTS = [false, true];

    private readonly StubBrowserDocument _document = new();
    private readonly StubChangeFeed _feed = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(DUE.AddDays(-2), new TimeOnly(9, 0), TimeSpan.Zero));

    private Func<MyTaskRow, MyTaskRow> _change = row => row;
    private Func<MyTaskGroup, MyTaskGroup> _changeGroup = group => group;
    private string _sectionName = "Later";
    private bool _isSectionFolded;
    private TaskRowRights _rights = RightsTo(CHANGED);

    public MyTaskRowRenderTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserDocument>(_document);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), Mine);
        Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default), () => [_rights with { }, RightsTo(OTHER)]);
    }

    [Fact]
    public void Every_property_of_a_row_has_a_change_to_test() =>
        Assert.Equal(typeof(MyTaskRow).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Order(), CHANGES.Keys.Order());

    [Theory]
    [MemberData(nameof(ROW_CHANGES))]
    public async Task A_change_of_one_task_renders_its_row_alone_and_as_a_new_page_shows_it(string property, bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        _change = CHANGES[property];
        await ReadAgainAsync(page);

        Assert.Equal((1, 0), renders.Since());
        AssertShownAsAfresh(page, RowId(CHANGED, isBoard));
    }

    [Fact]
    public async Task A_list_whose_rights_are_known_at_once_shows_its_first_rows_and_the_rest_once_those_are_drawn()
    {
        TaskCompletionSource drawn = new();
        _document.Drawn = drawn.Task;
        List<MyTaskRow> rows = Enumerable.Range(1, TaskRowEditing.FIRST_ROWS + 1).Select(id => new MyTaskRow(new TaskRow(id, $"Shot {id}", WorkStatus.ToDo, 0), null, true)).ToList();
        MyTaskGroup second = MyTaskLists.Group(rows[^1]) with { SectionId = SECTION, Name = "Later" };
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([MyTaskLists.Group([.. rows.SkipLast(1)]), second]));
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        page.WaitForElement("#my-task-1");
        Assert.Equal(TaskRowEditing.FIRST_ROWS, page.FindAll("li[id^=my-task-]").Count);
        Assert.Equal(string.Empty, page.Find(".list-empty").TextContent);

        await page.InvokeAsync(drawn.SetResult);

        page.WaitForElement($"#my-task-{rows.Count}");
        Assert.Empty(page.FindAll(".list-empty"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public void Opening_and_closing_a_task_renders_its_row_alone(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);
        string closed = isBoard ? $"{MyTasksPage.ROUTE}?view=board" : MyTasksPage.ROUTE;

        Navigate(page.Find($"#{RowId(CHANGED, isBoard)} a.row-link").GetAttribute("href")!);
        page.WaitForElement("#task-pane");
        Assert.Contains(isBoard ? "board-card-open" : "task-row-open", page.Find($"#{RowId(CHANGED, isBoard)}").ClassList);
        Assert.Equal((1, 0), renders.Since());

        Navigate(closed);
        page.WaitForAssertion(() => Assert.DoesNotContain(isBoard ? "board-card-open" : "task-row-open", page.Find($"#{RowId(CHANGED, isBoard)}").ClassList));
        Assert.Equal((2, 0), renders.Since());
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task A_task_that_comes_after_the_last_renders_the_one_that_was_last_alone(bool isBoard)
    {
        _changeGroup = group => group with { YourMove = group.YourMove.Take(2).ToList() };
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        page.Find($"#my-task-actions-{OTHER}-button").Click();
        Assert.True(page.Find($"#my-task-actions-{OTHER}-down").HasAttribute("disabled"));
        RowRenders renders = new(page);

        _changeGroup = group => group;
        await ReadAgainAsync(page);

        Assert.Equal((0, 1), renders.Since());
        Assert.False(page.Find($"#my-task-actions-{OTHER}-down").HasAttribute("disabled"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task A_task_put_above_the_first_lets_that_one_go_up(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        page.Find($"#my-task-actions-{CHANGED}-button").Click();
        Assert.True(page.Find($"#my-task-actions-{CHANGED}-up").HasAttribute("disabled"));
        RowRenders renders = new(page);

        _changeGroup = group => group with { YourMove = [group.YourMove[2], group.YourMove[0], group.YourMove[1]] };
        await ReadAgainAsync(page);

        Assert.Equal((1, 1), renders.Since());
        Assert.False(page.Find($"#my-task-actions-{CHANGED}-up").HasAttribute("disabled"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public void Moving_a_task_by_its_menu_closes_the_menu(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        page.Find($"#my-task-actions-{CHANGED}-button").Click();
        _changeGroup = group => group with { YourMove = [group.YourMove[1], group.YourMove[0], group.YourMove[2]] };

        page.Find($"#my-task-actions-{CHANGED}-down").Click();

        page.WaitForAssertion(() => Assert.Equal("false", page.Find($"#my-task-actions-{CHANGED}-button").GetAttribute("aria-expanded")));
        Assert.Equal([OTHER, CHANGED, LAST], page.FindComponents<TaskFlags>().Select(flags => flags.Instance.Task.Id).Take(3));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Another_name_of_a_section_reaches_the_menu_of_every_row(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        page.Find($"#my-task-actions-{CHANGED}-button").Click();
        RowRenders renders = new(page);

        _sectionName = "Soon";
        await ReadAgainAsync(page);

        Assert.Equal((1, 1), renders.Since());
        Assert.Equal("Soon", page.Find($"#my-task-actions-{CHANGED}-to-{SECTION}").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public void Another_address_of_the_page_reaches_the_link_of_every_row_and_another_order_its_menu(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        page.Find($"#my-task-actions-{CHANGED}-button").Click();
        page.Find("#sort-menu").Click();

        page.Find("#task-sort-DueDate").Change("on");

        page.WaitForAssertion(() => Assert.All([CHANGED, OTHER], id => Assert.Contains("sort=", page.Find($"#{RowId(id, isBoard)} a.row-link").GetAttribute("href"))));
        Assert.True(page.Find($"#my-task-actions-{CHANGED}-down").HasAttribute("disabled"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task A_new_day_renders_every_row_as_the_page_reads_again_and_writes_dates_that_came_near_without_their_year(bool isBoard)
    {
        _change = row => row with { Task = row.Task with { DueDate = NEXT_YEAR } };
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        Assert.Contains("5 Jul 2027", page.Find($"#{RowId(CHANGED, isBoard)}").TextContent);
        RowRenders renders = new(page);

        _clock.SetUtcNow(new DateTimeOffset(NEXT_YEAR.AddDays(-30), new TimeOnly(9, 0), TimeSpan.Zero));
        await ReadAgainAsync(page);

        Assert.Equal((1, 1), renders.Since());
        Assert.Contains("5 Jul", page.Find($"#{RowId(CHANGED, isBoard)}").TextContent);
        Assert.DoesNotContain("2027", page.Find($"#{RowId(CHANGED, isBoard)}").TextContent);
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public void The_browser_finds_each_task_it_drags_right_in_its_list_and_no_component_around_it(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);

        IRenderedComponent<RenderedOnChange<MyTaskRowInputs>> row = page.FindComponents<RenderedOnChange<MyTaskRowInputs>>()[0];

        Assert.Equal(CHANGED, row.Instance.Inputs.Row.Task.Id);
        Assert.Empty(row.FindAll("[data-drag-id]"));
        Assert.Equal(3, page.FindAll("[data-drop-list]")[0].Children.Count(task => task.HasAttribute("data-drag-id")));
    }

    [Fact]
    public async Task A_screen_turned_into_a_phones_takes_the_handle_of_every_row()
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(false);
        RowRenders renders = new(page);

        await page.InvokeAsync(() => _document.ResizeAsync(true));

        Assert.Equal((1, 1), renders.Since());
        Assert.Empty(page.FindAll("#my-lists li [data-drag-handle]"));
    }

    [Fact]
    public async Task Other_rights_to_a_task_render_its_row_alone()
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(false);
        RowRenders renders = new(page);

        _rights = _rights with { Dates = _rights.Dates! with { CanChange = false } };
        await ReadAgainAsync(page);

        Assert.Equal((1, 0), renders.Since());
        Assert.Empty(page.FindAll($"#due-of-{CHANGED}"));
        Assert.NotEmpty(page.FindAll($"#due-of-{OTHER}"));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Reading_the_same_tasks_again_renders_no_row(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        await ReadAgainAsync(page);

        Assert.Equal((0, 0), renders.Since());
    }

    [Fact]
    public async Task Reading_the_same_tasks_again_renders_no_date_in_a_row()
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(false);
        IRenderedComponent<TaskDueCell> date = page.FindComponents<TaskDueCell>().First(cell => cell.Instance.Task.Id == OTHER);
        int before = date.RenderCount;

        await ReadAgainAsync(page);

        Assert.Equal(before, date.RenderCount);
    }

    [Fact]
    public async Task Rights_that_come_after_the_rows_render_them()
    {
        TaskCompletionSource<IReadOnlyList<TaskRowRights>> held = Server.HoldNext<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default));
        IRenderedComponent<MyTasksPage> page = Show();
        Assert.Empty(page.FindAll($"#due-of-{CHANGED}"));
        RowRenders renders = new(page);

        await page.InvokeAsync(() => held.SetResult([_rights]));

        page.WaitForElement($"#due-of-{CHANGED}");
        Assert.Equal((1, 0), renders.Since());
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task A_task_that_waits_no_more_and_is_done_shows_as_on_a_new_page(bool isBoard)
    {
        _changeGroup = group => group with { CompletedThisWeek = [] };
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        Assert.Single(page.FindAll($"#{RowId(WAITING, isBoard)} .waits-on"));

        _changeGroup = group => group with { WaitingOnOthers = [], CompletedThisWeek = group.WaitingOnOthers };
        await ReadAgainAsync(page);

        Assert.Empty(page.FindAll(".waits-on"));
        AssertShownAsAfresh(page, RowId(WAITING, isBoard));
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public async Task Selecting_a_task_renders_no_row(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(isBoard);
        RowRenders renders = new(page);

        await page.InvokeAsync(() => Services.GetRequiredService<ISelection>().Toggle(new RowPick(RowId(CHANGED, isBoard), null)));

        Assert.Equal([CHANGED], Services.GetRequiredService<ISelection>().TaskIds);
        Assert.Equal((0, 0), renders.Since());
    }

    [Fact]
    public void Folding_a_group_renders_no_row()
    {
        IRenderedComponent<MyTasksPage> page = ShowRows(false);
        RowRenders renders = new(page);

        _isSectionFolded = true;
        page.Find($"#my-section-{SECTION}-fold").Click();

        Assert.True(page.Find($"div:has(> #my-section-{SECTION}-tasks)").HasAttribute("hidden"));
        Assert.Equal((0, 0), renders.Since());
    }

    [Theory]
    [MemberData(nameof(LAYOUTS))]
    public void The_page_goes_through_a_groups_tasks_as_often_for_many_as_for_few(bool isBoard)
    {
        Assert.Equal(PassesOver(4, isBoard), PassesOver(40, isBoard));
    }

    [GeneratedRegex(" blazor:[^=]+=\"[^\"]*\"")]
    private static partial Regex HandlerIds();

    private static TaskRowRights RightsTo(long taskId) => new(taskId, true, new TaskDateRights(taskId, true, true, "Design"));

    private static string RowId(long taskId, bool isBoard) => isBoard ? $"my-card-{taskId}" : $"my-task-{taskId}";

    private static string MarkupOf(IRenderedComponent<MyTasksPage> page, string elementId) => HandlerIds().Replace(page.Find($"#{elementId}").OuterHtml, string.Empty);

    private static MyTaskRow Row(long taskId, string name) =>
        new(new TaskRow(taskId, name, WorkStatus.ToDo, 0, DueDate: DUE, OriginalDueDate: DUE) { Likes = new LikesView(["Huda Karim"], false) }, 1, true) { ProjectName = "Spring release" };

    /// <summary>My Tasks as a new read of them answers, sharing no list with the read before.</summary>
    private MyTasks Mine()
    {
        MyTaskGroup recent = new(null, null, [_change(Row(CHANGED, "Rig the cape")), Row(OTHER, "Judge the walk") with { Owed = [new OwedOfKind(OwedKind.Decision, 1, null)] }, Row(LAST, "Pick a palette")],
            [Row(WAITING, "Wait for sound") with { WaitsOn = [new WaitedOn("Sara Nasser")] }], [], [MyTaskFoldKind.WaitingOnOthers, MyTaskFoldKind.CompletedThisWeek]);
        return new MyTasks([_changeGroup(recent), MyTaskLists.Group(Row(14, "Light the set")) with { SectionId = SECTION, Name = _sectionName, IsFolded = _isSectionFolded }]);
    }

    /// <summary>How often the page goes through the <paramref name="count" /> tasks of a group from its first read until it shows them.</summary>
    private int PassesOver(int count, bool isBoard)
    {
        CountedRows rows = new(Enumerable.Range(1, count).Select(id => Row(id, $"Task {id}")).ToList());
        _changeGroup = group => group with { YourMove = rows };
        IRenderedComponent<MyTasksPage> page = ShowAt(isBoard);
        page.WaitForElement($"#{RowId(count, isBoard)}");
        return rows.Passes;
    }

    /// <summary>Checks that the row with <paramref name="elementId" /> shows on <paramref name="page" /> what it shows on a page opened now.</summary>
    private void AssertShownAsAfresh(IRenderedComponent<MyTasksPage> page, string elementId)
    {
        string shown = MarkupOf(page, elementId);
        IRenderedComponent<MyTasksPage> afresh = Show();
        afresh.WaitForElement($"#{elementId}");
        afresh.WaitForAssertion(() => Assert.Equal(MarkupOf(afresh, elementId), shown));
    }

    private void Navigate(string path) => Services.GetRequiredService<BunitNavigationManager>().NavigateTo(path);

    private IRenderedComponent<MyTasksPage> Show() => RenderSignedIn<MyTasksPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));

    private IRenderedComponent<MyTasksPage> ShowAt(bool isBoard)
    {
        Navigate(isBoard ? $"{MyTasksPage.ROUTE}?view=board" : MyTasksPage.ROUTE);
        return Show();
    }

    private IRenderedComponent<MyTasksPage> ShowRows(bool isBoard)
    {
        IRenderedComponent<MyTasksPage> page = ShowAt(isBoard);
        page.WaitForElement(isBoard ? $"#{RowId(OTHER, true)}" : $"#due-of-{OTHER}");
        return page;
    }

    /// <summary>Has the page read My Tasks again, as a live update does.</summary>
    private Task ReadAgainAsync(IRenderedComponent<MyTasksPage> page) => page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.MyWork, ME)));

    /// <summary>Rows that count how often they are gone through.</summary>
    private sealed class CountedRows(IReadOnlyList<MyTaskRow> rows) : IReadOnlyList<MyTaskRow>
    {
        public int Passes { get; private set; }

        public int Count => rows.Count;

        public MyTaskRow this[int index] => rows[index];

        public IEnumerator<MyTaskRow> GetEnumerator()
        {
            Passes++;
            return rows.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>How often the rows of the two tasks rendered since this was made, counted by the marks after its name, which render with the row alone.</summary>
    private sealed class RowRenders(IRenderedComponent<MyTasksPage> page)
    {
        private readonly int _changed = RowMarks.Of(page, CHANGED).RenderCount;
        private readonly int _other = RowMarks.Of(page, OTHER).RenderCount;

        public (int Changed, int Other) Since() => (RowMarks.Of(page, CHANGED).RenderCount - _changed, RowMarks.Of(page, OTHER).RenderCount - _other);
    }
}
