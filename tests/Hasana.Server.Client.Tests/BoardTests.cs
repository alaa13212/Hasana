using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class BoardTests : LocalisedContextBase
{
    private readonly StubProjectService _projects = new();
    private readonly StubTaskService _tasks = new();
    private readonly StubTaskHomeService _homes = new();
    private readonly StubBrowserBoard _board = new();
    private readonly StubBrowserElements _elements = new();

    public BoardTests()
    {
        Services.AddSingleton<IProjectService>(_projects);
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<ITaskHomeService>(_homes);
        Services.AddSingleton<ICustomFieldService>(new StubCustomFieldService());
        Services.AddSingleton<ITagService>(new StubTagService());
        Services.AddSingleton<IFollowerService>(new StubFollowerService());
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(new StubTaskActivityService());
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserBoard>(_board);
        Services.AddSingleton<IWorkingCalendarService>(new StubWorkingCalendarService());
        Services.AddSingleton(TimeProvider.System);
    }

    [Theory]
    [InlineData("en", "No section", "Move to", "List", "Board")]
    [InlineData("ar", "بلا قسم", "نقل إلى", "قائمة", "لوحة")]
    public void The_board_shows_a_column_per_section_with_its_cards_and_speaks_its_language(string code, string noSection, string moveTo, string list, string board)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal([noSection + "1", "Polish1"], page.FindAll("#board h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("Set up the rig", page.Find("#board-column-none #board-task-name-21").TextContent.Trim());
        Assert.Equal("Review shots", page.Find("#board-column-31 #board-task-name-22").TextContent.Trim());
        Assert.Equal(moveTo, page.Find("#move-task-21").TextContent.Trim());
        Assert.Equal([list, board], page.FindAll("#view-tabs a").Select(tab => tab.TextContent.Trim()));
    }

    [Fact]
    public void A_card_shows_the_status_and_how_many_subtasks_the_task_has()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("In progress", page.Find("#board-task-21 .badge").TextContent);
        Assert.Equal("2 subtasks", page.Find("#board-task-21 .text-sm").TextContent);
        Assert.Equal(["21", "22"], page.FindAll("#board [data-task-id]").Select(card => card.GetAttribute("data-task-id")));
        Assert.Equal(["", "31"], page.FindAll("#board [data-board-column]").Select(column => column.GetAttribute("data-section-id") ?? string.Empty));
    }

    [Fact]
    public void Closed_cards_are_dimmed()
    {
        UseLanguage("en");
        _projects.Launch = _projects.LaunchWithClosedTasks;

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["board-task-23", "board-task-24"], page.FindAll("#board .task-done").Select(card => card.Id));
    }

    [Fact]
    public void Grouping_under_Done_gives_the_board_a_last_column_of_the_closed_cards_that_nothing_drops_into()
    {
        UseLanguage("en");
        _projects.Launch = _projects.LaunchWithClosedTasks;
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#group-done").Change(true);

        Assert.Equal(["No section1", "Polish1", "Done2"], page.FindAll("#board h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["board-task-23", "board-task-24"], page.FindAll("#board-column-done article").Select(card => card.Id));
        Assert.Equal(["", "31"], page.FindAll("#board [data-board-column]").Select(column => column.GetAttribute("data-section-id") ?? string.Empty));
        Assert.Single(page.FindAll("#move-task-23"));
        Assert.Empty(page.FindAll("#quick-add-done"));
    }

    [Fact]
    public void Clicking_a_cards_name_opens_the_pane_with_the_name_selected()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#board-task-name-22").Click();

        Assert.Equal("Review shots", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal(1, _elements.Selections);
    }

    [Fact]
    public void Clicking_empty_card_space_only_opens_the_pane()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#board-task-22").Click();

        Assert.Equal("Review shots", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal(0, _elements.Selections);
    }

    [Fact]
    public async Task Dragging_is_on_for_an_editor_and_a_drop_moves_the_task_to_its_place_in_the_section()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.True(_board.IsDragging);

        await page.InvokeAsync(() => _board.DropAsync(new BoardDrop(21, StubProjectService.SECTION, 1)));

        MoveTaskForm sent = Assert.Single(_homes.Moves);
        Assert.Equal((21L, StubProjectService.LAUNCH, (long?)StubProjectService.SECTION), (sent.TaskId, sent.ProjectId, sent.SectionId));
        Assert.Equal(((long?)22, false), (sent.NeighbourId, sent.IsAfterNeighbour));
        Assert.Equal(2, _projects.Queries.Count);
    }

    [Fact]
    public async Task A_drop_names_the_card_it_lands_before_or_else_the_one_it_lands_after_or_none_in_an_empty_column()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        await page.InvokeAsync(() => _board.DropAsync(new BoardDrop(21, StubProjectService.SECTION, 2)));
        await page.InvokeAsync(() => _board.DropAsync(new BoardDrop(21, null, 1)));

        Assert.Equal([((long?)22, true), (null, false)], _homes.Moves.Select(move => (move.NeighbourId, move.IsAfterNeighbour)));
    }

    [Fact]
    public async Task A_drop_on_a_grouped_board_names_a_neighbour_among_the_open_cards_it_shows()
    {
        UseLanguage("en");
        _projects.Launch = _projects.LaunchWithClosedTasks;
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#group-done").Change(true);

        await page.InvokeAsync(() => _board.DropAsync(new BoardDrop(StubProjectService.REVIEW_TASK, null, 1)));
        await page.InvokeAsync(() => _board.DropAsync(new BoardDrop(StubProjectService.REVIEW_TASK, null, 2)));

        Assert.Equal([((long?)StubProjectService.SETUP_TASK, false), (StubProjectService.SETUP_TASK, true)], _homes.Moves.Select(move => (move.NeighbourId, move.IsAfterNeighbour)));
    }

    [Fact]
    public void The_move_to_menu_of_a_grouped_board_counts_and_names_only_the_open_cards_of_a_section()
    {
        UseLanguage("en");
        _projects.Launch = _projects.LaunchWithClosedTasks;
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#group-done").Change(true);

        page.Find($"#move-task-{StubProjectService.SHIPPED_TASK}").Click();
        Assert.Equal(["1", "2"], page.FindAll($"#move-position-{StubProjectService.SHIPPED_TASK} option").Select(option => option.TextContent));
        page.Find($"#move-position-{StubProjectService.SHIPPED_TASK}").Change("0");
        page.Find($"#move-go-{StubProjectService.SHIPPED_TASK}").Click();

        MoveTaskForm sent = Assert.Single(_homes.Moves);
        Assert.Equal((StubProjectService.SHIPPED_TASK, (long?)null, (long?)StubProjectService.SETUP_TASK, false), (sent.TaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour));
    }

    [Fact]
    public void The_move_to_menu_sends_nothing_when_the_place_is_left_as_it_is()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#move-task-21").Click();

        page.Find("#move-go-21").Click();

        Assert.Empty(_homes.Moves);
        Assert.Empty(page.FindAll("#move-section-21"));
    }

    [Fact]
    public async Task A_refused_drop_says_why_and_leaves_the_board_as_it_was()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        _homes.Refusal = Refusal.ProjectChangeNotAllowed;

        await page.InvokeAsync(() => _board.DropAsync(new BoardDrop(21, null, 2)));

        Assert.Contains("can create and change its projects", page.Find("#board-refusal, [role=alert]").TextContent);
    }

    [Fact]
    public void Someone_who_may_not_change_the_project_gets_no_dragging_no_move_menu_and_no_quick_add()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { CanEdit = false };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.False(_board.IsDragging);
        Assert.Empty(page.FindAll("#move-task-21, #move-task-22, #board form"));
    }

    [Fact]
    public void The_move_to_menu_lists_the_sections_and_the_places_in_the_one_picked()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#move-task-21").Click();

        Assert.Equal(["No section", "Polish"], page.FindAll("#move-section-21 option").Select(option => option.TextContent));
        Assert.Equal(["1"], page.FindAll("#move-position-21 option").Select(option => option.TextContent));
        page.Find("#move-section-21").Change("1");
        Assert.Equal(["1", "2"], page.FindAll("#move-position-21 option").Select(option => option.TextContent));
    }

    [Fact]
    public void The_move_to_menu_sends_the_section_and_place_through_the_same_move_a_drop_uses_and_closes()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#move-task-21").Click();

        page.Find("#move-section-21").Change("1");
        page.Find("#move-position-21").Change("0");
        page.Find("#move-go-21").Click();

        MoveTaskForm sent = Assert.Single(_homes.Moves);
        Assert.Equal((21L, StubProjectService.LAUNCH, (long?)StubProjectService.SECTION), (sent.TaskId, sent.ProjectId, sent.SectionId));
        Assert.Equal(((long?)22, false), (sent.NeighbourId, sent.IsAfterNeighbour));
        Assert.Empty(page.FindAll("#move-section-21"));
    }

    [Fact]
    public void The_board_fits_a_phone()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#move-task-21").Click();

        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_list_is_the_default_view_and_the_tabs_link_between_the_two()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, StubProjectService.LAUNCH));

        Assert.Empty(page.FindAll("#board"));
        Assert.Equal(["/projects/1", "/projects/1?view=board"], page.FindAll("#view-tabs a").Select(tab => tab.GetAttribute("href")));
        Assert.Contains("tab-active", page.Find("#view-list").ClassList);
    }

    private IRenderedComponent<ProjectPage> Show()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(StubProjectService.LAUNCH));
        return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, StubProjectService.LAUNCH));
    }
}
