using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Likes;
using Hasana.Application.Palette;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Palette;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Command palette does to the open task, the highlighted row and the open project, and what it creates.</summary>
public sealed class PaletteActionTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const string PALETTE = "#command-palette";
    private const string FIELD = "#palette-text";

    private static readonly SignedInPerson ME = new(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true);
    private static readonly PersonSummary MYSELF = new(1, "Huda", "me@alnoor.example");

    /// <summary>A task on which the person may do everything.</summary>
    private static readonly TaskDetail MINE_TO_CHANGE = DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.ToDo, CanEditDueDate = true, CanReturn = true, CanDelete = true };

    /// <summary>A task the person may only read.</summary>
    private static readonly TaskDetail READ_ONLY = MINE_TO_CHANGE with
    {
        CanEdit = false, CanAssign = false, CanEditDueDate = false, CanReturn = false, CanAddToProject = false, CanFollow = false, CanDelete = false,
    };

    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserShortcuts _keyboard = new();
    private readonly StubBrowserClipboard _clipboard = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private IRenderedComponent<ShortcutKeys> _keys = null!;
    private IRenderedComponent<CommandPalette> _palette = null!;

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    private string Address => Navigation.ToBaseRelativePath(Navigation.Uri);

    private List<string> Headings => _palette.FindAll($"{PALETTE} [role=group] > .palette-heading").Select(heading => Plain(heading.TextContent)).ToList();

    private List<string> Names => _palette.FindAll($"{PALETTE} .palette-name").Select(name => Plain(name.TextContent)).ToList();

    public PaletteActionTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserShortcuts>(_keyboard);
        Services.AddSingleton<IBrowserClipboard>(_clipboard);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [MYSELF]);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), [new TeamChoice(5, "Engineering", [])]);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.Lead | TeamRight.WorkOnProjects)));
        Answer(MINE_TO_CHANGE);
    }

    [Theory]
    [InlineData("en", "Task: Set up the rig", "Mark complete", "Mark in progress", "Request approval", "Delete task", "Pages")]
    [InlineData("ar", "المهمة: Set up the rig", "تحديد كمكتملة", "تحديد كقيد التنفيذ", "طلب الموافقة", "حذف المهمة", "الصفحات")]
    public async Task The_actions_of_the_open_task_come_first_with_their_keys(string code, string heading, string complete, string start, string approval, string delete, string pages)
    {
        UseLanguage(code);
        ShowPane();

        await OpenAsync();

        Assert.Equal([heading, pages], Headings);
        Assert.Equal(complete, Names[0]);
        Assert.Contains("Ctrl", _palette.Find($"{PALETTE} [role=option]").TextContent, StringComparison.Ordinal);
        Assert.Superset(new HashSet<string> { start, approval, delete }, Names.ToHashSet());
        Assert.Equal("true", _palette.Find($"{PALETTE} [role=option]").GetAttribute("aria-selected"));
        AssertFitsAPhone(_palette);
    }

    [Fact]
    public async Task What_the_person_may_not_do_is_left_out()
    {
        Answer(READ_ONLY);
        ShowPane();

        await OpenAsync();

        Assert.Equal(["Write a comment", "Like", "Copy task link", "Save as template"], _palette.FindAll("[id^=palette-act-] .palette-name").Select(name => name.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "mark in progress")]
    [InlineData("ar", "mark in progress")]
    [InlineData("ar", "قيد التنفيذ")]
    public async Task An_action_is_found_by_its_name_in_the_language_shown_and_in_English(string code, string typed)
    {
        UseLanguage(code);
        ShowPane();
        await OpenAsync();
        await SearchAsync(typed);

        await PressEnterAsync();

        Assert.Equal([WorkStatus.InProgress], Statuses());
    }

    [Theory]
    [InlineData("Pick the assignee", "#task-assignee-menu")]
    [InlineData("Edit the description", "#task-form")]
    public async Task An_action_that_needs_an_answer_closes_the_palette_and_opens_the_panes_own_control(string action, string opened)
    {
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();
        Assert.Empty(pane.FindAll(opened));

        await PickFirstAsync(action);

        pane.WaitForElement(opened);
        Assert.Equal(1, _elements.DialogsLeft);
        Assert.Empty(Names);
    }

    [Theory]
    [InlineData("Request approval", "request-approval")]
    [InlineData("Return to Intake", "return-task")]
    [InlineData("Hand off", "hand-off-task")]
    public async Task An_action_with_a_dialog_opens_it(string action, string dialog)
    {
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();

        await PickFirstAsync(action);

        pane.WaitForAssertion(() => Assert.Contains($"{dialog}-open", _elements.Pressed));
    }

    [Fact]
    public async Task Delete_asks_first()
    {
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();

        await PickFirstAsync("Delete task");

        pane.WaitForAssertion(() => Assert.Contains(TaskPane.DELETE_ID, _elements.Pressed));
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.DeleteTaskAsync(0, default)));
    }

    [Theory]
    [InlineData("en", "Give verdict")]
    [InlineData("ar", "تقديم قرار المراجعة")]
    public async Task A_verdict_goes_to_its_form_and_is_not_recorded(string code, string action)
    {
        UseLanguage(code);
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.AnyOne, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(MYSELF)], [MYSELF],
            [new ReviewRoundView(1, DefaultServerAnswers.OMAR, DefaultServerAnswers.POSTED, [])]) { CanAnswer = true };
        Answer(MINE_TO_CHANGE with { Status = WorkStatus.InReview, Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable]) });
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();
        Assert.Equal(action, Names[0]);

        await PickFirstAsync(action);

        Assert.NotNull(pane.Find("#verdict-comment-5"));
        Assert.Contains("verdict-comment-5", _elements.Focused);
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.GiveVerdictAsync(default!, default)));
    }

    [Fact]
    public async Task A_decision_goes_to_its_form_and_is_not_recorded()
    {
        DecisionRoundView round = new(1, DefaultServerAnswers.OMAR, MYSELF, "Which colour?", string.Empty, new(DateOnly.FromDateTime(DefaultServerAnswers.POSTED.Date), 2), [], DefaultServerAnswers.POSTED);
        Answer(MINE_TO_CHANGE with { DecisionRequests = [new DecisionRequestView(7, 1, false, true, true, false, [round], CanAnswer: true)] });
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();

        await PickFirstAsync("Give decision");

        Assert.NotNull(pane.Find("#decide-answer-7"));
        Assert.Contains("decide-answer-7", _elements.Focused);
        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.DecideAsync(default!, default)));
    }

    [Theory]
    [InlineData("Accept", "accept-task-open")]
    [InlineData("Ask requester", "ask-requester-open")]
    [InlineData("Forward", "forward-task-open")]
    [InlineData("Merge", "merge-task-open")]
    [InlineData("Decline", "decline-task-open")]
    public async Task Each_triage_choice_opens_its_dialog(string action, string button)
    {
        Answer(MINE_TO_CHANGE with { Triage = new TriageRights(CanTriage: true, CanClaim: true), Requester = DefaultServerAnswers.OMAR, Assignee = null });
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();

        await PickFirstAsync(action);

        pane.WaitForAssertion(() => Assert.Equal(button, _elements.Pressed[^1]));
        Assert.NotEmpty(pane.FindAll($"#{button}"));
    }

    [Fact]
    public async Task Copy_link_copies_the_tasks_address_and_says_so()
    {
        ShowPane();
        await OpenAsync();

        await PickFirstAsync("Copy task link");

        Assert.EndsWith("projects/1?task=21", Assert.Single(_clipboard.Copied), StringComparison.Ordinal);
        Assert.Equal("Link copied.", _keys.Find("#shortcut-message").TextContent.Trim());
    }

    [Fact]
    public async Task An_action_on_the_highlighted_row_runs_without_opening_the_pane()
    {
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();
        await OpenAsync();
        Assert.Equal(["Task: Set up the rig", "Project: Launch", "Pages"], Headings);

        await PickFirstAsync("Like");

        Assert.True(Assert.Single(Server.Sent<ILikeService, LikeForm>(service => service.SetLikeAsync(default!, default))).IsLiked);
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Fact]
    public async Task An_action_on_the_highlighted_row_that_needs_an_answer_opens_the_pane_first()
    {
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();
        await OpenAsync();

        await PickFirstAsync("Pick the assignee");

        page.WaitForElement("#task-pane #task-assignee-menu");
    }

    [Fact]
    public async Task Nothing_is_listed_or_picked_until_the_highlighted_task_is_read()
    {
        await ShowRowAsync();
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        Task opening = OpenAsync();
        Assert.Empty(Names);
        Assert.NotEmpty(_palette.FindAll(".palette-waiting"));
        await PressEnterAsync();
        Assert.Empty(Statuses());

        reading.SetResult(MINE_TO_CHANGE);
        await opening;

        Assert.Equal([WorkStatus.Done], Statuses());
    }

    [Fact]
    public async Task What_was_opened_last_is_awaited_below_the_actions()
    {
        StubBrowserStorage storage = new();
        storage.Values["hasana.recent.1"] = "hasana:task/118";
        Services.AddSingleton<IBrowserStorage>(storage);
        TaskCompletionSource<IReadOnlyList<PaletteItem>> reading = Server.HoldNext<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default));
        ShowPane();
        Task opening = OpenAsync();

        Assert.Equal(["Task: Set up the rig", "Opened recently", "Pages"], _palette.FindAll(".palette-heading").Select(heading => Plain(heading.TextContent)));
        Assert.Equal("true", _palette.Find("[id^=palette-act-]").GetAttribute("aria-selected"));

        reading.SetResult([]);
        await opening;
    }

    [Theory]
    [InlineData("en", "Project: Launch", "New status update", "Project settings", "Pin to the menu", "Board")]
    [InlineData("ar", "المشروع: Launch", "تحديث حالة جديد", "إعدادات المشروع", "تثبيت في القائمة", "لوحة")]
    public async Task The_actions_of_the_open_project_come_first(string code, string heading, string update, string settings, string pin, string board)
    {
        UseLanguage(code);
        ShowKeys();
        ShowProject();

        await OpenAsync();

        Assert.Equal(heading, Headings[0]);
        Assert.Equal([update, settings, pin], Names.Take(3));
        Assert.Contains(board, Names);
        AssertFitsAPhone(_palette);
    }

    [Theory]
    [InlineData("new status", "projects/1/status-updates/new")]
    [InlineData("project settings", "projects/1/settings")]
    [InlineData("board", "projects/1?view=board")]
    public async Task An_action_of_the_project_opens_its_address(string typed, string address)
    {
        ShowKeys();
        ShowProject();
        await OpenAsync();

        await PickFirstAsync(typed);

        Assert.Equal(address, Address);
    }

    [Fact]
    public async Task The_open_project_is_pinned()
    {
        ShowKeys();
        ShowProject();
        await OpenAsync();

        await PickFirstAsync("Pin to the menu");

        Assert.Equal([DefaultServerAnswers.LAUNCH], Server.Sent<IProjectService, long>(service => service.PinProjectAsync(0, default)));
    }

    [Fact]
    public async Task A_Status_update_is_offered_only_to_who_may_post_one()
    {
        ShowKeys();
        ShowProject(DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false });
        await OpenAsync();
        Assert.DoesNotContain("New status update", Names);
    }

    [Fact]
    public async Task Once_the_project_is_left_its_actions_are_gone()
    {
        ShowKeys();
        ShowProject();
        await DisposeComponentsAsync();
        ShowKeys();

        await OpenAsync();

        Assert.Equal(["Pages"], Headings);
    }

    [Theory]
    [InlineData("en", "create", "Create", new[] { "Create task", "Create project", "Create portfolio" })]
    [InlineData("ar", "إنشاء", "إنشاء", new[] { "إنشاء مهمة", "إنشاء مشروع", "إنشاء محفظة" })]
    [InlineData("ar", "create", "إنشاء", new[] { "إنشاء مهمة", "إنشاء مشروع", "إنشاء محفظة" })]
    public async Task Typing_offers_what_can_be_created(string code, string typed, string heading, string[] creates)
    {
        UseLanguage(code);
        ShowKeys();
        await OpenAsync();
        Assert.DoesNotContain(heading, Headings);

        await SearchAsync(typed);

        Assert.Equal([heading], Headings);
        Assert.Equal(creates, Names.SkipLast(1));
    }

    [Theory]
    [InlineData(TeamRight.None, new string[0])]
    [InlineData(TeamRight.WorkOnProjects, new[] { "Create task", "Create project" })]
    [InlineData(TeamRight.Lead | TeamRight.WorkOnProjects, new[] { "Create task", "Create project", "Create portfolio" })]
    public async Task Only_what_the_person_may_create_is_offered(TeamRight right, string[] creates)
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, right)));
        ShowKeys();
        await OpenAsync();

        await SearchAsync("create");

        Assert.Equal(creates, Names.SkipLast(1));
    }

    [Fact]
    public async Task What_can_be_created_waits_for_the_persons_rights_without_moving_what_stands()
    {
        TaskCompletionSource<TeamList> reading = Server.HoldNext<ITeamService, TeamList>(service => service.GetTeamsAsync(default));
        ShowKeys();
        Server.Answer<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default), [new PaletteItem { Kind = PaletteKind.Project, Id = 4, Name = "Create the world" }]);
        Task opening = OpenAsync();
        await SearchAsync("create");
        Assert.Equal(["Projects"], Headings);

        reading.SetResult(DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.WorkOnProjects)));
        await opening;

        _palette.WaitForAssertion(() => Assert.Equal(["Projects", "Create"], Headings));
    }

    [Fact]
    public async Task Creating_a_project_opens_its_own_dialog_once()
    {
        ShowKeys();
        await OpenAsync();
        await PickFirstAsync("Create project");

        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);

        page.WaitForAssertion(() => Assert.Equal(["create-project-open"], _elements.Pressed));
        Assert.Equal("projects", Address);
    }

    [Fact]
    public async Task Creating_a_portfolio_opens_its_own_dialog_once()
    {
        ShowKeys();
        await OpenAsync();
        await PickFirstAsync("Create portfolio");

        IRenderedComponent<PortfoliosPage> page = RenderSignedIn<PortfoliosPage>(ME);

        page.WaitForAssertion(() => Assert.Equal(["create-portfolio-open"], _elements.Pressed));
        Assert.Equal("portfolios", Address);
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal).Trim();

    private void Answer(TaskDetail task) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), task);

    private IEnumerable<WorkStatus> Statuses() => Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)).Select(form => form.Status);

    private void ShowKeys()
    {
        _keys = Render<ShortcutKeys>(parameters => parameters.Add(keys => keys.Me, ME));
        _palette = Render<CommandPalette>(parameters => parameters.Add(palette => palette.Me, ME));
    }

    /// <summary>Has the elements the page presses clicked on <paramref name="screen" />.</summary>
    private IRenderedComponent<TScreen> Clicking<TScreen>(IRenderedComponent<TScreen> screen) where TScreen : IComponent
    {
        _elements.OnPress = id =>
        {
            if (screen.FindAll($"#{id}") is not [IElement element])
                return false;

            if (!element.HasAttribute("commandfor"))
                _ = screen.InvokeAsync(() => element.Click());

            return true;
        };
        return screen;
    }

    private IRenderedComponent<TaskPane> ShowPane()
    {
        ShowKeys();
        return Clicking(RenderSignedIn<TaskPane>(ME, parameters => parameters.Add(pane => pane.TaskId, TASK)));
    }

    private IRenderedComponent<ProjectPage> ShowProject(ProjectDetail? detail = null)
    {
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            (detail ?? DefaultServerAnswers.LAUNCH_DETAIL) with { Sections = [new SectionView(null, null, [new TaskRow(TASK, "Set up the rig", WorkStatus.ToDo, 0)])] });
        return Clicking(RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)));
    }

    /// <summary>Shows a project with its one task highlighted and no pane open.</summary>
    private async Task<IRenderedComponent<ProjectPage>> ShowRowAsync()
    {
        ShowKeys();
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _keyboard.PressAsync(Shortcut.NextRow);
        return page;
    }

    private Task OpenAsync() => _palette.InvokeAsync(_palette.Instance.OpenAsync);

    private async Task SearchAsync(string text)
    {
        Task typing = _palette.Find(FIELD).InputAsync(text);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;
    }

    private Task PressEnterAsync() => _palette.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

    /// <summary>Types <paramref name="text" /> and picks the first entry with Enter.</summary>
    private async Task PickFirstAsync(string text)
    {
        await SearchAsync(text);
        await PressEnterAsync();
    }
}
