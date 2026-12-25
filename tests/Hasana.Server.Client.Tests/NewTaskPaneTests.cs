using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The pane of a new task, which exists nowhere until Enter.</summary>
public sealed class NewTaskPaneTests : LocalisedContextBase
{
    private const string PANE = "#new-task-pane";
    private const long CREATED = DefaultServerAnswers.SETUP_TASK;

    private static readonly SignedInPerson ME = new(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true);

    private readonly StubBrowserElements _elements = new();

    private IPageInView Page => Services.GetRequiredService<IPageInView>();

    public NewTaskPaneTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskService, long>(service => service.CreateTaskAsync(default!, default), CREATED);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.Lead | TeamRight.WorkOnProjects)));
    }

    [Theory]
    [InlineData("en", "New task", "Task name", "Project", "Create task")]
    [InlineData("ar", "مهمة جديدة", "اسم المهمة", "المشروع", "إنشاء مهمة")]
    public async Task It_asks_for_a_name_and_a_project_alone(string code, string heading, string name, string project, string create)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();

        await BeginAsync(page);

        Assert.Equal(heading, page.Find($"{PANE} h2").TextContent);
        Assert.Equal(name, page.Find("#new-task-name").GetAttribute("placeholder"));
        Assert.Contains(project, page.Find("#new-task-form").TextContent, StringComparison.Ordinal);
        Assert.Equal(create, page.Find("#new-task-form button[type=submit]").TextContent.Trim());
        Assert.Contains("new-task-name", _elements.Focused);
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task Closing_it_leaves_nothing()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");

        page.Find("#close-new-task").Click();

        Assert.Empty(page.FindAll(PANE));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task On_a_project_it_starts_with_that_project_and_opens_the_task_it_creates_for_nobody()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);

        page.Find("#new-task-name").Change("Draw the map");
        page.Find("#new-task-form").Submit();

        page.WaitForElement("#task-pane");
        Assert.Empty(page.FindAll(PANE));
        NewTaskForm sent = Assert.Single(Sent());
        Assert.Equal(("Draw the map", DefaultServerAnswers.LAUNCH, false), (sent.Name, sent.ProjectId, sent.IsOwnWhereAllowed));
    }

    [Fact]
    public async Task On_My_Tasks_no_project_is_picked_and_the_task_is_its_makers_own()
    {
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");
        page.Find("#new-task-form").Submit();
        Assert.Empty(Sent());
        Assert.Contains("Choose the project the task goes in.", page.Find(PANE).TextContent, StringComparison.Ordinal);

        page.Find("#new-task-project").Click();
        page.FindAll("#new-task-project-menu [role=option] button").Single(option => option.TextContent.Contains("Launch", StringComparison.Ordinal)).Click();
        page.Find("#new-task-form").Submit();

        page.WaitForAssertion(() => Assert.Single(Sent()));
        Assert.Equal((DefaultServerAnswers.LAUNCH, true), (Sent()[0].ProjectId, Sent()[0].IsOwnWhereAllowed));
    }

    [Fact]
    public async Task A_page_that_shows_no_pane_goes_to_My_Tasks_where_the_task_is_nobodys()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("/teams");

        await Page.BeginTaskAsync();
        Assert.Equal("my-tasks", navigation.ToBaseRelativePath(navigation.Uri));
        Assert.False(navigation.History.First().Options.ReplaceHistoryEntry);
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);

        page.WaitForElement(PANE);
        page.Find("#new-task-name").Change("Draw the map");
        page.Find("#new-task-project").Click();
        page.FindAll("#new-task-project-menu [role=option] button").First().Click();
        page.Find("#new-task-form").Submit();
        page.WaitForAssertion(() => Assert.False(Assert.Single(Sent()).IsOwnWhereAllowed));
        Assert.False(Page.TakeBegunTask());
    }

    [Fact]
    public async Task Only_projects_the_person_works_on_are_offered()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);

        page.Find("#new-task-project").Click();

        Assert.Empty(page.FindAll("#new-task-project-menu [role=option]"));
        Assert.Contains("No project here takes your tasks.", page.Find(PANE).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_takes_the_place_of_the_open_task_and_opening_another_takes_its_place()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#task-name-21").Click();
        page.WaitForElement("#task-pane");

        await BeginAsync(page);
        Assert.Empty(page.FindAll("#task-pane"));

        page.Find("#task-name-21").Click();
        page.WaitForElement("#task-pane");
        Assert.Empty(page.FindAll(PANE));
    }

    private IReadOnlyList<NewTaskForm> Sent() => Server.Sent<ITaskService, NewTaskForm>(service => service.CreateTaskAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowProject() => RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private async Task BeginAsync<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent
    {
        await page.InvokeAsync(Page.BeginTaskAsync);
        page.WaitForElement(PANE);
    }
}
