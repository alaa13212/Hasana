using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.HomePages;
using Hasana.Application.People;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.HomePages;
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
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(null, TeamRight.Lead | TeamRight.WorkOnProjects));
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

        page.Find("#close-new-task").Click();

        Assert.Empty(_elements.OpenedDialogs);
        Assert.Empty(page.FindAll(PANE));
        Assert.Empty(Sent());
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public async Task Closing_it_with_a_name_typed_asks_first_and_staying_keeps_the_name(string code, string asks)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);
        page.Find("#new-task-name").Input("Draw the map");

        page.Find("#close-new-task").Click();

        Assert.Equal(["new-task-leave-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, page.Find("#new-task-leave-dialog-title").TextContent);
        page.Find("#new-task-leave-stay").Click();
        Assert.Single(page.FindAll(PANE));
        Assert.Equal("new-task-name", _elements.Focused[^1]);
        page.Find("#close-new-task").Click();
        page.Find("#new-task-leave").Click();
        Assert.Empty(page.FindAll(PANE));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task Leaving_the_page_or_opening_a_task_asks_before_a_typed_name_is_lost_and_a_filter_does_not()
    {
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(ProjectPage.RouteOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);
        page.Find("#new-task-name").Input("Draw the map");
        string here = navigation.Uri;

        await page.InvokeAsync(() => navigation.NavigateTo("/teams"));
        Assert.Equal(here, navigation.Uri);
        Assert.Single(_elements.OpenedDialogs);
        page.Find("#new-task-leave-stay").Click();

        await page.InvokeAsync(() => navigation.NavigateTo($"{here}?view=board"));
        Assert.EndsWith("?view=board", navigation.Uri, StringComparison.Ordinal);
        Assert.Single(_elements.OpenedDialogs);

        await page.InvokeAsync(() => navigation.NavigateTo($"{here}?task=21"));
        Assert.Equal(2, _elements.OpenedDialogs.Count);
        page.Find("#new-task-leave").Click();
        Assert.EndsWith("?task=21", navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Creating_the_task_leaves_nothing_to_ask_about()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");

        page.Find("#new-task-form").Submit();

        page.WaitForElement("#task-pane");
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public async Task Another_project_closes_an_empty_pane()
    {
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(ProjectPage.RouteOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);

        await page.InvokeAsync(() => navigation.NavigateTo(ProjectPage.RouteOf(99)));
        page.Render(parameters => parameters.Add(shown => shown.ProjectId, 99));

        Assert.Empty(_elements.OpenedDialogs);
        Assert.Empty(page.FindAll(PANE));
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
        DefaultServerAnswers.AnswerRights(Server, _ => TeamRights.NONE);
        IRenderedComponent<ProjectPage> page = ShowProject();
        await BeginAsync(page);

        page.Find("#new-task-project").Click();

        Assert.Empty(page.FindAll("#new-task-project-menu [role=option]"));
        Assert.Contains("No project here takes your tasks.", page.Find(PANE).TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", false, TeamSource.Hasana, "Ask a team lead to make you a member", null)]
    [InlineData("ar", false, TeamSource.Hasana, "اطلب من قائد فريق", null)]
    [InlineData("en", true, TeamSource.Hasana, "you can add yourself to a team", "/teams")]
    [InlineData("ar", true, TeamSource.Hasana, "يمكنك إضافة نفسك إلى فريق", "/teams")]
    [InlineData("en", false, TeamSource.ProviderGroups, "ask a workspace admin which group to join", null)]
    [InlineData("ar", false, TeamSource.ProviderGroups, "اسأل مسؤول مساحة العمل", null)]
    [InlineData("en", true, TeamSource.ProviderGroups, "join a group there", "/admin/team-source")]
    [InlineData("ar", true, TeamSource.ProviderGroups, "انضم هناك إلى مجموعة", "/admin/team-source")]
    public async Task Without_a_project_to_add_to_it_says_how_the_person_can_join_a_team(string code, bool isAdmin, TeamSource source, string joining, string? address)
    {
        UseLanguage(code);
        AnswerNoProjects(TeamRights.NONE, source);
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME with { IsWorkspaceAdmin = isAdmin });
        await BeginAsync(page);

        Assert.Contains(joining, page.WaitForElement("#no-project-help").TextContent, StringComparison.Ordinal);
        Assert.Equal(address is null ? [] : [address], page.FindAll("#no-project-help a").Select(link => link.GetAttribute("href")!));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "You can create one.")]
    [InlineData("ar", "يمكنك إنشاء مشروع.")]
    public async Task Whoever_works_in_a_team_without_projects_may_create_one(string code, string create)
    {
        UseLanguage(code);
        AnswerNoProjects(TemplateAnswers.WORKS_ON_PROJECTS, TeamSource.Hasana);
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(page);

        Assert.Contains(create, page.WaitForElement("#no-project-help").TextContent, StringComparison.Ordinal);
        Assert.Equal("/projects?create=true", page.Find("#no-project-create").GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "Keep as a private note")]
    [InlineData("ar", "الاحتفاظ به كملاحظة خاصة")]
    public async Task What_was_typed_is_kept_in_a_private_note_that_the_Home_page_then_shows(string code, string keep)
    {
        UseLanguage(code);
        AnswerNoProjects(TeamRights.NONE, TeamSource.Hasana);
        Server.Answer<IPrivateNoteService, long>(service => service.AddNoteAsync(default), 9);
        Server.Answer<IPrivateNoteService, SavedDescription>(service => service.RenameNoteAsync(default!, default), new SavedDescription("Draw the map", string.Empty, 1));
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(page);
        await page.Find("#new-task-name").ChangeAsync("Draw the map");
        Assert.Equal(keep, page.WaitForElement("#no-project-note").TextContent.Trim());

        await page.Find("#no-project-note").ClickAsync();

        PrivateNoteTitleForm sent = Assert.Single(Server.Sent<IPrivateNoteService, PrivateNoteTitleForm>(service => service.RenameNoteAsync(default!, default)));
        Assert.Equal((9L, "Draw the map"), (sent.NoteId, sent.Title));
        Assert.Equal(WidgetKind.PrivateNotes, Assert.Single(Server.Sent<IHomePageService, WidgetForm>(service => service.AddWidgetAsync(default!, default))).Kind);
        Assert.EndsWith("/?note=9", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(_elements.OpenedDialogs);
        Assert.Empty(page.FindAll(PANE));
    }

    [Fact]
    public async Task A_refused_note_says_why_and_leaves_what_was_typed_and_a_retry_adds_no_second_one()
    {
        AnswerNoProjects(TeamRights.NONE, TeamSource.Hasana);
        Server.Answer<IPrivateNoteService, long>(service => service.AddNoteAsync(default), 9);
        Server.Refuse<IPrivateNoteService, SavedDescription>(service => service.RenameNoteAsync(default!, default), Refusal.UnknownPrivateNote);
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(page);
        await page.Find("#new-task-name").ChangeAsync("Draw the map");

        await page.WaitForElement("#no-project-note").ClickAsync();
        Assert.NotEmpty(page.FindAll("#no-project-help [role=alert]"));
        Assert.Equal("Draw the map", page.Find("#new-task-name").GetAttribute("value") ?? page.Find("#new-task-name").TextContent);
        await page.Find("#no-project-note").ClickAsync();

        Assert.Single(Server.CallsTo<IPrivateNoteService>(service => service.AddNoteAsync(default)));
        Assert.DoesNotContain("note=", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaving_for_another_page_asks_before_what_was_typed_is_lost()
    {
        AnswerNoProjects(TemplateAnswers.WORKS_ON_PROJECTS, TeamSource.Hasana);
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(ME);
        await BeginAsync(page);
        page.WaitForElement("#no-project-help");
        await page.Find("#new-task-name").ChangeAsync("Draw the map");
        string before = Services.GetRequiredService<NavigationManager>().Uri;

        Services.GetRequiredService<NavigationManager>().NavigateTo("/projects?create=true");

        page.WaitForAssertion(() => Assert.Equal(["new-task-leave-dialog"], _elements.OpenedDialogs));
        Assert.Equal(before, Services.GetRequiredService<NavigationManager>().Uri);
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
        DefaultServerAnswers.AnswerRights(Server, _ => TeamRights.NONE);
        IRenderedComponent<ProjectPage> page = ShowProject();
        TaskCompletionSource<IReadOnlyList<ProjectSummary>> reading = HoldProjects();
        await BeginAsync(page);
        page.Find("#new-task-name").Change("Draw the map");
        page.Find("#new-task-form").Submit();

        reading.SetResult([]);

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

    /// <summary>Has the reader hold <paramref name="rights" /> in every team, none of which has a project.</summary>
    private void AnswerNoProjects(TeamRights rights, TeamSource source)
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => rights) with { Source = source });
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetWorkedProjectsAsync(default), []);
    }

    private TaskCompletionSource<IReadOnlyList<ProjectSummary>> HoldProjects() =>
        Server.HoldNext<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetWorkedProjectsAsync(default));

    private IReadOnlyList<NewTaskForm> Sent() => Server.Sent<ITaskService, NewTaskForm>(service => service.CreateTaskAsync(default!, default));

    private IRenderedComponent<ProjectPage> ShowProject() => RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private async Task BeginAsync<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent
    {
        await page.InvokeAsync(Page.BeginTaskAsync);
        page.WaitForElement(PANE);
    }
}
