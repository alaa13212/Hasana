using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class RowShortcutTests : LocalisedContextBase
{
    private const long ME = 1;
    private const long SECTION = 31;
    private const long EMPTY = 32;

    /// <summary>A project of 11 and 12 in no section, 13 and 14 in Polish, nothing in Ship and 15 done in Polish.</summary>
    private static readonly ProjectDetail LAUNCH = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections =
        [
            new SectionView(null, null, [Row(11), Row(12)]),
            new SectionView(SECTION, "Polish", [Row(13), Row(14)]),
            new SectionView(EMPTY, "Ship", []),
        ],
    };

    private readonly StubBrowserShortcuts _keyboard = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserStorage _storage = new();
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserDocument _document = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public RowShortcutTests()
    {
        Services.AddSingleton<IBrowserShortcuts>(_keyboard);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserDocument>(_document);
        AnswerProject(LAUNCH);
    }

    [Fact]
    public async Task J_and_K_move_through_the_list_from_section_to_section_and_stop_at_its_ends()
    {
        ShowProject();

        Assert.Equal(["task-11", "task-12", "task-13", "task-14", "task-14"], await PressEachAsync(Shortcut.NextRow, 5));
        Assert.Equal(["task-13", "task-12", "task-11", "task-11"], await PressEachAsync(Shortcut.PreviousRow, 4));
    }

    [Fact]
    public async Task A_folded_section_is_passed_over_and_subtasks_that_show_are_not()
    {
        AnswerProject(LAUNCH with { Sections = [new SectionView(null, null, [Row(DefaultServerAnswers.SETUP_TASK) with { SubtaskCount = 2 }]), .. LAUNCH.Sections.Skip(1)] });
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#task-expand-21").Click();
        page.Find("#section-fold-31").Click();

        Assert.Equal(["task-21", "task-41", "task-42", "task-42"], await PressEachAsync(Shortcut.NextRow, 4));
    }

    [Fact]
    public async Task Enter_opens_the_highlighted_task_and_the_open_pane_then_shows_each_row_reached()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await PressEachAsync(Shortcut.NextRow, 2);
        Assert.Empty(page.FindAll("#task-pane"));

        await _keyboard.PressAsync(Shortcut.OpenRow);
        Assert.Contains("task-row-open", page.Find("#task-12").ClassList);

        await _keyboard.PressAsync(Shortcut.NextRow);

        Assert.Contains("task-row-open", page.Find("#task-13").ClassList);
        Assert.Equal(0, _elements.Selections);
    }

    [Fact]
    public async Task The_keys_go_on_from_a_task_opened_by_a_click()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#task-13").Click();

        await _keyboard.PressAsync(Shortcut.NextRow);

        Assert.Equal("task-14", _keyboard.Highlighted);
    }

    [Fact]
    public async Task The_highlight_stays_after_a_live_update_and_a_row_that_left_gives_its_place_to_the_next()
    {
        ShowProject();
        await PressEachAsync(Shortcut.NextRow, 2);

        AnswerProject(LAUNCH with { Sections = [new SectionView(null, null, [Row(10), Row(11), Row(12)]), .. LAUNCH.Sections.Skip(1)] });
        int redrawn = _keyboard.Redrawn;
        await RefreshProjectAsync();
        Assert.Equal("task-12", _keyboard.Highlighted);
        Assert.True(_keyboard.Redrawn > redrawn);

        AnswerProject(LAUNCH with { Sections = [new SectionView(null, null, [Row(10), Row(11)]), .. LAUNCH.Sections.Skip(1)] });
        await RefreshProjectAsync();

        Assert.Equal(["task-13"], await PressEachAsync(Shortcut.NextRow, 1));
    }

    [Theory]
    [InlineData(2, Shortcut.MoveRowUp, null, 11L, false)]
    [InlineData(1, Shortcut.MoveRowDown, null, 12L, true)]
    [InlineData(3, Shortcut.MoveRowUp, null, 12L, true)]
    [InlineData(2, Shortcut.MoveRowDown, SECTION, 13L, false)]
    [InlineData(4, Shortcut.MoveRowDown, EMPTY, null, false)]
    public async Task Ctrl_and_an_arrow_moves_the_task_in_the_list_and_past_the_edge_into_the_section_beside(int steps, Shortcut key, long? section, long? neighbour, bool isAfter)
    {
        ShowProject();
        string? highlighted = (await PressEachAsync(Shortcut.NextRow, steps)).Last();

        await _keyboard.PressAsync(key);

        MoveTaskForm sent = Assert.Single(Moves());
        Assert.Equal((highlighted, section, neighbour, isAfter), ($"task-{sent.TaskId}", sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour));
        Assert.Equal(highlighted, _keyboard.Highlighted);
    }

    [Fact]
    public async Task A_second_move_waits_for_the_first_and_starts_from_where_it_left_the_task()
    {
        ShowProject();
        await PressEachAsync(Shortcut.NextRow, 1);
        TaskCompletionSource<ProjectDetail> reloaded = Server.HoldNext<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default));

        Task first = _keyboard.PressAsync(Shortcut.MoveRowDown);
        Task second = _keyboard.PressAsync(Shortcut.MoveRowDown);
        Assert.Single(Moves());
        reloaded.SetResult(LAUNCH with { Sections = [new SectionView(null, null, [Row(12), Row(11)]), .. LAUNCH.Sections.Skip(1)] });
        await Task.WhenAll(first, second);

        Assert.Equal([(null, 12L), (SECTION, 13L)], Moves().Select(sent => (sent.SectionId, sent.NeighbourId)));
    }

    [Fact]
    public async Task A_folded_section_unfolds_for_the_task_moved_into_it()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#section-fold-31").Click();
        await PressEachAsync(Shortcut.NextRow, 2);

        await _keyboard.PressAsync(Shortcut.MoveRowDown);

        Assert.Equal("true", page.Find("#section-fold-31").GetAttribute("aria-expanded"));
    }

    [Theory]
    [InlineData("en", false, TaskSort.Position, "You can't change the order here.")]
    [InlineData("ar", false, TaskSort.Position, "لا يمكنك تغيير الترتيب هنا.")]
    [InlineData("en", true, TaskSort.DueDate, "Sort by section order to move tasks.")]
    [InlineData("ar", true, TaskSort.DueDate, "رتّب حسب ترتيب القسم لنقل المهام.")]
    public async Task Where_the_person_may_not_order_the_list_the_keys_say_so_and_move_nothing(string code, bool canEdit, TaskSort sort, string words)
    {
        UseLanguage(code);
        AnswerProject(LAUNCH with { CanEdit = canEdit, Sort = sort });
        IRenderedComponent<ShortcutKeys> keys = ShowKeys();
        Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, LAUNCH.Id));
        await PressEachAsync(Shortcut.NextRow, 1);

        await _keyboard.PressAsync(Shortcut.MoveRowDown);

        Assert.Equal(words, keys.Find("#shortcut-message[role=status]").TextContent.Trim());
        Assert.Empty(Moves());
    }

    [Theory]
    [InlineData("en", Shortcut.ColumnToTheRight, Shortcut.ColumnToTheLeft)]
    [InlineData("ar", Shortcut.ColumnToTheLeft, Shortcut.ColumnToTheRight)]
    public async Task On_the_board_the_arrow_towards_the_end_of_the_line_goes_to_the_next_column(string code, Shortcut next, Shortcut previous)
    {
        UseLanguage(code);
        ShowBoard();
        await PressEachAsync(Shortcut.NextRow, 2);

        Assert.Equal(["board-task-14", "board-task-14"], await PressEachAsync(next, 2));
        Assert.Equal(["board-task-12"], await PressEachAsync(previous, 1));
    }

    [Fact]
    public async Task On_the_board_ctrl_and_an_arrow_moves_a_card_only_within_its_column()
    {
        ShowBoard();
        await PressEachAsync(Shortcut.NextRow, 2);

        await _keyboard.PressAsync(Shortcut.MoveRowDown);
        Assert.Empty(Moves());

        await _keyboard.PressAsync(Shortcut.MoveRowUp);
        MoveTaskForm sent = Assert.Single(Moves());
        Assert.Equal((12L, null, 11L, false), (sent.TaskId, sent.SectionId, sent.NeighbourId!.Value, sent.IsAfterNeighbour));
    }

    [Fact]
    public async Task The_keys_go_through_My_Tasks_with_its_open_folds_and_open_the_task()
    {
        ShowMyTasks(MyTasksPage.ROUTE);

        Assert.Equal(["my-task-11", "my-task-12", "my-task-19", "my-task-13", "my-task-13"], await PressEachAsync(Shortcut.NextRow, 5));
        await _keyboard.PressAsync(Shortcut.OpenRow);

        Assert.Contains("task=13", Navigation.Uri);
    }

    [Theory]
    [InlineData(1, Shortcut.MoveRowDown, 11L, null, null)]
    [InlineData(2, Shortcut.MoveRowUp, 12L, null, 11L)]
    [InlineData(2, Shortcut.MoveRowDown, 12L, 5L, 13L)]
    [InlineData(4, Shortcut.MoveRowUp, 13L, null, null)]
    public async Task Ctrl_and_an_arrow_orders_My_Tasks_and_past_the_edge_changes_the_section(int steps, Shortcut key, long task, long? section, long? before)
    {
        ShowMyTasks(MyTasksPage.ROUTE);
        await PressEachAsync(Shortcut.NextRow, steps);

        await _keyboard.PressAsync(key);

        MoveMyTaskForm sent = Assert.Single(MyMoves());
        Assert.Equal((task, section, before), (sent.TaskId, sent.SectionId, sent.BeforeTaskId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_task_goes_past_the_edge_again_once_the_group_picked_on_a_phone_is_no_longer_shown_alone(bool isRemoved)
    {
        _document.IsPhone = true;
        ShowKeys();
        IRenderedComponent<MyTasksPage> page = ShowMyTasksPage(MyTasksPage.ROUTE);
        page.Find("#my-groups-section-5").Change("on");
        Assert.Equal(["my-task-13"], await PressEachAsync(Shortcut.NextRow, 1));
        await _keyboard.PressAsync(Shortcut.MoveRowUp);
        Assert.Empty(MyMoves());

        if (isRemoved)
        {
            page.Find("#my-section-actions-5-button").Click();
            AnswerMyTasks(6);
            page.Find("#my-section-remove-5").Click();
        }
        else
        {
            await page.InvokeAsync(() => _document.ResizeAsync(false));
        }

        await _keyboard.PressAsync(Shortcut.MoveRowUp);

        MoveMyTaskForm sent = Assert.Single(MyMoves());
        Assert.Equal((13L, null, null), (sent.TaskId, sent.SectionId, sent.BeforeTaskId));
    }

    [Fact]
    public async Task A_card_on_the_My_Tasks_board_stays_in_its_column_and_a_filtered_list_says_how_to_order_it()
    {
        IRenderedComponent<ShortcutKeys> keys = ShowMyTasks($"{MyTasksPage.ROUTE}?view=board");
        Assert.Equal(["my-card-11", "my-card-12"], await PressEachAsync(Shortcut.NextRow, 2));
        await _keyboard.PressAsync(Shortcut.MoveRowDown);

        await keys.InvokeAsync(() => Navigation.NavigateTo($"{MyTasksPage.ROUTE}?view=list".WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late)))));
        await PressEachAsync(Shortcut.NextRow, 1);
        await _keyboard.PressAsync(Shortcut.MoveRowDown);

        Assert.Equal("Clear the filter to reorder.", keys.Find("#shortcut-message").TextContent.Trim());
        Assert.Empty(Server.CallsTo<IMyWorkService>(service => service.MoveAsync(default!, default)));
    }

    [Fact]
    public async Task The_keys_go_through_an_Intake_and_open_its_requests()
    {
        ShowKeys();
        Render<IntakePage>(parameters => parameters.Add(page => page.TeamId, 1));

        Assert.Equal(["intake-task-21"], await PressEachAsync(Shortcut.NextRow, 1));
        await _keyboard.PressAsync(Shortcut.OpenRow);

        Assert.EndsWith("/teams/1/intake?task=21", Navigation.Uri);
    }

    [Fact]
    public async Task The_keys_go_through_the_Inbox_and_open_its_items()
    {
        ShowKeys();
        RenderSignedIn<InboxPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));

        Assert.Equal(["inbox-item-1", "inbox-item-3", "inbox-item-2"], await PressEachAsync(Shortcut.NextRow, 3));
        await _keyboard.PressAsync(Shortcut.OpenRow);
        Assert.EndsWith("item=2", Navigation.Uri);

        await _keyboard.PressAsync(Shortcut.PreviousRow);

        Assert.EndsWith("item=3", Navigation.Uri);
    }

    [Fact]
    public async Task In_search_results_a_row_that_is_no_task_is_only_highlighted_while_the_pane_is_open()
    {
        SearchGroup<ProjectSummary> projects = new([DefaultServerAnswers.PROJECTS[0]], 1);
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default),
            SearchResults.Empty with { Tasks = new SearchGroup<TaskResult>([new TaskResult(21, "Set up the rig", WorkStatus.ToDo, 1, "Launch")], 1), Projects = projects });
        ShowKeys();
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig")));
        Render<SearchPage>();

        await PressEachAsync(Shortcut.NextRow, 1);
        await _keyboard.PressAsync(Shortcut.OpenRow);
        Assert.EndsWith("&task=21", Navigation.Uri);

        long project = DefaultServerAnswers.PROJECTS[0].Id;
        Assert.Equal([$"search-project-{project}"], await PressEachAsync(Shortcut.NextRow, 1));
        Assert.EndsWith("&task=21", Navigation.Uri);

        await _keyboard.PressAsync(Shortcut.OpenRow);
        Assert.EndsWith($"/projects/{project}", Navigation.Uri);
    }

    [Fact]
    public async Task Another_search_starts_from_its_first_row_and_the_same_one_read_again_goes_on()
    {
        AnswerSearch(21, 22, 23);
        ShowKeys();
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig")));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        await PressEachAsync(Shortcut.NextRow, 2);

        AnswerSearch(20, 21, 22, 23);
        await ReadAgainAsync(page);
        Assert.Equal(["search-task-23"], await PressEachAsync(Shortcut.NextRow, 1));

        await page.InvokeAsync(() => Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("cape"))));

        Assert.Null(_keyboard.Highlighted);
        Assert.Equal(["search-task-20"], await PressEachAsync(Shortcut.NextRow, 1));
    }

    [Fact]
    public async Task Another_queue_of_the_Inbox_starts_from_its_first_item()
    {
        ShowKeys();
        IRenderedComponent<InboxPage> page = RenderSignedIn<InboxPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));
        await PressEachAsync(Shortcut.NextRow, 3);

        await page.InvokeAsync(() => Navigation.NavigateTo(InboxLink.PathOf(InboxView.Archived)));
        await page.InvokeAsync(() => Navigation.NavigateTo(InboxLink.PathOf(InboxView.All)));

        Assert.Equal(["inbox-item-1"], await PressEachAsync(Shortcut.NextRow, 1));
    }

    [Fact]
    public async Task A_subtask_and_a_search_result_keep_their_row_when_the_one_above_goes()
    {
        AnswerProject(LAUNCH with { Sections = [new SectionView(null, null, [Row(DefaultServerAnswers.SETUP_TASK) with { SubtaskCount = 2 }])] });
        IRenderedComponent<ProjectPage> project = ShowProject();
        project.Find("#task-expand-21").Click();
        CompletionCheck subtask = CheckOf(project, 42);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { SubtaskSections = [new SectionView(null, null, [Row(42)])] });
        await _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, DefaultServerAnswers.SETUP_TASK));
        Assert.Empty(project.FindAll("#task-41"));
        Assert.Same(subtask, CheckOf(project, 42));

        AnswerSearch(21, 22);
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig")));
        IRenderedComponent<SearchPage> search = Render<SearchPage>();
        CompletionCheck result = CheckOf(search, 22);
        AnswerSearch(22);
        await ReadAgainAsync(search);
        Assert.Same(result, CheckOf(search, 22));

        static CompletionCheck CheckOf(IRenderedComponent<IComponent> page, long id) =>
            page.FindComponents<CompletionCheck>().Single(check => check.Instance.Task.Id == id).Instance;
    }

    [Fact]
    public async Task On_a_page_without_rows_the_keys_do_nothing()
    {
        ShowKeys();

        Assert.Equal([null, null], [.. await PressEachAsync(Shortcut.NextRow, 1), .. await PressEachAsync(Shortcut.MoveRowUp, 1)]);
    }

    private static TaskRow Row(long id) => new(id, $"Task {id}", WorkStatus.ToDo, 0);

    private void AnswerProject(ProjectDetail detail) => Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), detail);

    private void AnswerSearch(params long[] ids) => Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default),
        SearchResults.Empty with { Tasks = new SearchGroup<TaskResult>([.. ids.Select(id => new TaskResult(id, $"Task {id}", WorkStatus.ToDo, 1, "Launch") { Row = Row(id) })], ids.Length) });

    /// <summary>Has the page read the search it shows again, as it does after a change to a result.</summary>
    private static Task ReadAgainAsync(IRenderedComponent<SearchPage> page) =>
        page.InvokeAsync(() => page.FindComponent<RecordedDecisionDetails>().Instance.OnChanged.InvokeAsync());

    private IReadOnlyList<MoveTaskForm> Moves() => Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default));

    private IReadOnlyList<MoveMyTaskForm> MyMoves() => Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default));

    private Task RefreshProjectAsync() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, LAUNCH.Id));

    private IRenderedComponent<ShortcutKeys> ShowKeys() => Render<ShortcutKeys>(parameters => parameters.Add(keys => keys.HasLetters, true));

    private IRenderedComponent<ProjectPage> ShowProject()
    {
        ShowKeys();
        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, LAUNCH.Id));
    }

    private void ShowBoard()
    {
        Navigation.NavigateTo(ProjectLink.BoardPathOf(LAUNCH.Id));
        ShowProject();
    }

    private IRenderedComponent<ShortcutKeys> ShowMyTasks(string path)
    {
        IRenderedComponent<ShortcutKeys> keys = ShowKeys();
        ShowMyTasksPage(path);
        return keys;
    }

    private IRenderedComponent<MyTasksPage> ShowMyTasksPage(string path)
    {
        AnswerMyTasks(5);
        Navigation.NavigateTo(path);
        return RenderSignedIn<MyTasksPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));
    }

    /// <summary>Answers My Tasks of 11 and 12 with 19 completed in Recently assigned, and 13 in the section with <paramref name="sectionId" />.</summary>
    private void AnswerMyTasks(long sectionId)
    {
        MyTaskGroup recent = MyTaskLists.Group(Mine(11), Mine(12)) with { CompletedThisWeek = [Mine(19)], OpenFolds = [MyTaskFoldKind.CompletedThisWeek] };
        MyTaskGroup later = MyTaskLists.Group(Mine(13)) with { SectionId = sectionId, Name = "Later" };
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([recent, later]));

        static MyTaskRow Mine(long id) => new(Row(id), null, true);
    }

    /// <summary>Presses the key of <paramref name="shortcut" /> as many <paramref name="times" /> and tells which row was highlighted after each.</summary>
    private async Task<IReadOnlyList<string?>> PressEachAsync(Shortcut shortcut, int times)
    {
        List<string?> highlighted = [];
        for (int press = 0; press < times; press++)
        {
            await _keyboard.PressAsync(shortcut);
            highlighted.Add(_keyboard.Highlighted);
        }

        return highlighted;
    }
}
