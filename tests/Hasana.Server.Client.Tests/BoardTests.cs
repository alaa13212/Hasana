using Bunit;
using Hasana.Application.Sections;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class BoardTests : LocalisedContextBase
{
    private readonly StubBrowserDragging _board = new();
    private readonly StubBrowserElements _elements = new();

    public BoardTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(_board);
        Services.AddSingleton(TimeProvider.System);
    }

    [Theory]
    [InlineData("en", "No section", "Add section", "List", "Board")]
    [InlineData("ar", "بلا قسم", "إضافة قسم", "قائمة", "لوحة")]
    public void The_board_shows_a_column_per_section_with_its_cards_and_speaks_its_language(string code, string noSection, string addSection, string list, string board)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal([noSection + "1", "Polish"], page.FindAll("#board h2.section-title").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("Set up the rig", page.Find("#board-column-none #board-task-name-21").TextContent.Trim());
        Assert.Equal("Review shots", page.Find("#board-column-31 #board-task-name-22").TextContent.Trim());
        Assert.Equal(addSection, page.Find("#board > :last-child #add-section-form button").TextContent);
        Assert.Equal([list, board], page.FindAll("#view-list, #view-board").Select(tab => tab.TextContent.Trim()));
    }

    [Fact]
    public void A_card_shows_the_status_and_how_many_subtasks_the_task_has()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("In progress", page.Find("#board-task-21 .badge").TextContent);
        Assert.Equal("2 subtasks", page.Find("#board-task-21 .card-subtasks").GetAttribute("title"));
        Assert.Equal("2 subtasks", page.Find("#board-task-21 .card-subtasks .sr-only").TextContent);
        Assert.Equal(["21", "22"], page.FindAll("#board .board-card").Select(card => card.GetAttribute("data-drag-id")));
        Assert.Equal(["", "31"], page.FindAll("#board [data-drop-list]").Select(column => column.GetAttribute("data-section-id") ?? string.Empty));
    }

    [Fact]
    public void A_cards_checkbox_marks_its_task_done_without_opening_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#board-task-21 .check-circle").Click();

        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((21L, WorkStatus.Done), (sent.TaskId, sent.Status));
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Fact]
    public void A_card_of_a_task_nobody_has_yet_names_its_team_and_leaves_out_To_do()
    {
        UseLanguage("en");
        TaskRow task = new(21, "Set up the rig", WorkStatus.ToDo, 0, AssigneeTeamName: "Engineering");

        IRenderedComponent<TaskCard> card = Render<TaskCard>(parameters => parameters.Add(shown => shown.Task, task).Add(shown => shown.CanEdit, true));

        Assert.Equal("Engineering", card.Find(".card-who").TextContent.Trim());
        Assert.Equal("Engineering", card.Find(".card-who .team-mark").GetAttribute("title"));
        Assert.Empty(card.FindAll(".status-badge, .card-facts > :not(.card-who)"));
    }

    [Fact]
    public void A_card_names_who_the_task_is_assigned_to()
    {
        UseLanguage("en");
        TaskRow task = new(21, "Set up the rig", WorkStatus.ToDo, 0, new PersonSummary(4, "Huda Karim", "huda@example.com"));
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [task])] });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("Huda Karim", page.Find("#board-task-21 [role=img]").GetAttribute("aria-label"));
    }

    [Fact]
    public void Closed_cards_are_dimmed()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_WITH_CLOSED_TASKS);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["board-task-23", "board-task-24"], page.FindAll("#board .task-done").Select(card => card.Id));
    }

    [Fact]
    public void Grouping_under_Done_gives_the_board_a_last_column_of_the_closed_cards_that_nothing_drops_into()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_WITH_CLOSED_TASKS);
        IRenderedComponent<ProjectPage> page = Show();

        OpenFilter(page).Find("#group-done").Change(true);

        Assert.Equal(["No section1", "Polish", "Done2"], page.FindAll("#board h2.section-title").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["board-task-23", "board-task-24"], page.FindAll("#board-column-done article").Select(card => card.Id));
        Assert.Equal(["", "31"], page.FindAll("#board [data-drop-list]").Select(column => column.GetAttribute("data-section-id") ?? string.Empty));
        Assert.Empty(page.FindAll("#quick-add-done"));
    }

    [Fact]
    public void Clicking_a_cards_name_opens_the_pane_without_selecting_the_name()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#board-task-name-22").Click();

        Assert.Equal("Review shots", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal(0, _elements.Selections);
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

        await page.InvokeAsync(() => _board.DropAsync(new ItemDrop(21, DefaultServerAnswers.SECTION, 1)));

        MoveTaskForm sent = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
        Assert.Equal((21L, DefaultServerAnswers.LAUNCH, (long?)DefaultServerAnswers.SECTION), (sent.TaskId, sent.ProjectId, sent.SectionId));
        Assert.Equal(((long?)22, false), (sent.NeighbourId, sent.IsAfterNeighbour));
        Assert.Equal(2, Server.CallsTo<IProjectService>(service => service.GetProjectAsync(default!, default)).Count);
    }

    [Fact]
    public async Task A_drop_names_the_card_it_lands_before_or_else_the_one_it_lands_after_or_none_in_an_empty_column()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        await page.InvokeAsync(() => _board.DropAsync(new ItemDrop(21, DefaultServerAnswers.SECTION, 2)));
        await page.InvokeAsync(() => _board.DropAsync(new ItemDrop(21, null, 1)));

        Assert.Equal([((long?)22, true), (null, false)],
            Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default))
                .Select(move => (move.NeighbourId, move.IsAfterNeighbour)));
    }

    [Fact]
    public async Task A_drop_on_a_grouped_board_names_a_neighbour_among_the_open_cards_it_shows()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_WITH_CLOSED_TASKS);
        IRenderedComponent<ProjectPage> page = Show();
        OpenFilter(page).Find("#group-done").Change(true);

        await page.InvokeAsync(() => _board.DropAsync(new ItemDrop(DefaultServerAnswers.REVIEW_TASK, null, 1)));
        await page.InvokeAsync(() => _board.DropAsync(new ItemDrop(DefaultServerAnswers.REVIEW_TASK, null, 2)));

        Assert.Equal([((long?)DefaultServerAnswers.SETUP_TASK, false), (DefaultServerAnswers.SETUP_TASK, true)],
            Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default))
                .Select(move => (move.NeighbourId, move.IsAfterNeighbour)));
    }

    [Fact]
    public async Task A_refused_drop_says_why_and_leaves_the_board_as_it_was()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Server.Refuse<ITaskHomeService>(service => service.MoveTaskAsync(default!, default), Refusal.ProjectChangeNotAllowed);

        await page.InvokeAsync(() => _board.DropAsync(new ItemDrop(21, null, 2)));

        Assert.Contains("can create and change its projects", page.Find("#board-refusal, [role=alert]").TextContent);
    }

    [Fact]
    public void Someone_who_may_not_change_the_project_gets_no_dragging_and_no_quick_add()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.False(_board.IsDragging);
        Assert.Empty(page.FindAll("#board form"));
    }

    [Fact]
    public void The_board_fits_a_phone()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = OpenFilter(Show());

        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_list_is_the_default_view_and_the_tabs_link_to_each_view()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Empty(page.FindAll("#board"));
        Assert.Equal(["/projects/1?view=overview", "/projects/1", "/projects/1?view=board", "/projects/1?view=calendar", "/projects/1?view=timeline", "/projects/1?view=decisions", "/projects/1?view=report"], page.FindAll("#view-tabs a").Select(tab => tab.GetAttribute("href")));
        Assert.Contains("tab-active", page.Find("#view-list").ClassList);
    }

    private static IRenderedComponent<ProjectPage> OpenFilter(IRenderedComponent<ProjectPage> page)
    {
        page.Find("#show-tasks-button").Click();
        return page;
    }

    private IRenderedComponent<ProjectPage> Show()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));
        return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
    }
}
