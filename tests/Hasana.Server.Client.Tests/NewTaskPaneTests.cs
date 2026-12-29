using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.People;
using Hasana.Application.Projects;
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

    [Theory]
    [InlineData("en", "Pick the project to name a person or a day here.")]
    [InlineData("ar", "اختر المشروع لتكتب هنا شخصًا أو يومًا.")]
    public async Task A_person_and_a_day_typed_in_the_name_count_once_the_project_is_picked(string code, string hint)
    {
        const string line = "Draw the map @mona 5 Jan 2027";
        UseLanguage(code);
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), new NewTaskReach([new PersonSummary(8, "Mona Al-Saud", string.Empty)], true));
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(page);
        page.Find("#new-task-name").Focus();
        page.Find("#new-task-name").Input(line);
        page.Find("#new-task-name").Change(line);
        Assert.Contains(hint, page.Find("#new-task-form").TextContent, StringComparison.Ordinal);

        page.Find("#new-task-project").Click();
        page.FindAll("#new-task-project-menu [role=option] button").First().Click();

        page.WaitForAssertion(() => Assert.Contains("Mona Al-Saud", page.Find("#new-task-name-parts").TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain(hint, page.Find("#new-task-form").TextContent, StringComparison.Ordinal);
        page.Find("#new-task-form").Submit();

        page.WaitForAssertion(() => Assert.Single(Sent()));
        Assert.Equal(("Draw the map", 8L, new DateOnly(2027, 1, 5)), (Sent()[0].Name, Sent()[0].AssigneeId, Sent()[0].DueDate));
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

    [Theory]
    [InlineData("en", "Ask a team lead", "Create one", "Create project", "Go to your private notes")]
    [InlineData("ar", "اطلب من قائد فريق", "أنشئ مشروعًا", "إنشاء مشروع", "الانتقال إلى ملاحظاتك الخاصة")]
    public async Task Without_a_project_to_add_to_it_says_what_to_do_next(string code, string ask, string create, string createProject, string notes)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), Array.Empty<ProjectSummary>());
        IRenderedComponent<MyTasksPage> worker = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(worker);

        Assert.Contains(create, worker.WaitForElement("#no-project-help").TextContent, StringComparison.Ordinal);
        Assert.Equal([createProject, notes], worker.FindAll("#no-project-help a").Select(link => link.TextContent));
        Assert.Equal("/projects?create=true", worker.Find("#no-project-create").GetAttribute("href"));
        AssertFitsAPhone(worker);

        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));
        IRenderedComponent<MyTasksPage> guest = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(guest);

        Assert.Contains(ask, guest.WaitForElement("#no-project-help").TextContent, StringComparison.Ordinal);
        Assert.Equal([notes], guest.FindAll("#no-project-help a").Select(link => link.TextContent));

        guest.Find("#no-project-notes").Click();
        Assert.Empty(guest.FindAll(PANE));
    }

    [Fact]
    public async Task With_a_project_to_add_to_it_says_nothing_of_having_none()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();

        await BeginAsync(page);

        Assert.Empty(page.FindAll("#no-project-help"));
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

    [Fact]
    public async Task Creating_waits_for_the_projects_to_be_read()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        TaskCompletionSource<IReadOnlyList<ProjectSummary>> reading = HoldProjects();
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");
        page.Find("#new-task-form").Submit();
        Assert.Empty(Sent());
        Assert.DoesNotContain("Choose the project the task goes in.", page.Find(PANE).TextContent, StringComparison.Ordinal);

        reading.SetResult(DefaultServerAnswers.PROJECTS);

        page.WaitForAssertion(() => Assert.Equal(DefaultServerAnswers.LAUNCH, Assert.Single(Sent()).ProjectId));
    }

    [Fact]
    public async Task Creating_in_a_project_the_person_may_not_add_to_asks_for_another()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));
        IRenderedComponent<ProjectPage> page = ShowProject();
        TaskCompletionSource<IReadOnlyList<ProjectSummary>> reading = HoldProjects();
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");
        page.Find("#new-task-form").Submit();

        reading.SetResult(DefaultServerAnswers.PROJECTS);

        page.WaitForAssertion(() => Assert.Contains("Choose the project the task goes in.", page.Find(PANE).TextContent, StringComparison.Ordinal));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task The_pane_of_the_created_task_takes_the_focus()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#task-name-21").Click();
        page.WaitForElement("#task-pane");
        Assert.DoesNotContain("task-pane", _elements.Focused);
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");

        page.Find("#new-task-form").Submit();

        page.WaitForAssertion(() => Assert.Single(_elements.Focused, "task-pane"));
        Assert.Equal("-1", page.Find("#task-pane").GetAttribute("tabindex"));
    }

    [Fact]
    public async Task A_task_begun_while_the_project_is_read_is_the_projects()
    {
        TaskCompletionSource<ProjectDetail> reading = Server.HoldNext<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");

        reading.SetResult(DefaultServerAnswers.LAUNCH_DETAIL);
        page.WaitForElement("#view-tabs");
        page.Find("#new-task-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(("Draw the map", DefaultServerAnswers.LAUNCH), (Assert.Single(Sent()).Name, Sent()[0].ProjectId)));
    }

    [Fact]
    public async Task A_task_begun_while_a_persons_page_is_read_opens_there()
    {
        Server.HoldNext<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default));
        IRenderedComponent<PersonPage> page = RenderSignedIn<PersonPage>(ME, parameters => parameters.Add(shown => shown.PersonId, 5));

        await BeginAsync(page);

        Assert.NotEmpty(page.FindAll(".placeholder"));
    }

    private TaskCompletionSource<IReadOnlyList<ProjectSummary>> HoldProjects() =>
        Server.HoldNext<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default));

    private IReadOnlyList<NewTaskForm> Sent() => Server.Sent<ITaskService, NewTaskForm>(service => service.CreateTaskAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowProject() => RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private async Task BeginAsync<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent
    {
        await page.InvokeAsync(Page.BeginTaskAsync);
        page.WaitForElement(PANE);
    }
}
