using Hasana.Application.Pins;
using Hasana.Domain.Pins;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Palette;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Command palette does to the open task, the highlighted row and the open project, and what it creates.</summary>
public sealed class PaletteActionTests : ShortcutContextBase
{
    private const string PALETTE = "#command-palette";
    private const string FIELD = "#search-box";

    /// <summary>A task to do that the person may delete and mark as a milestone too.</summary>
    private static readonly TaskDetail TO_DO = MINE_TO_CHANGE with { Status = WorkStatus.ToDo, CanDelete = true, CanMarkMilestone = true };

    private readonly StubBrowserClipboard _clipboard = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private IRenderedComponent<SearchBox> _palette = null!;

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    private string Address => Navigation.ToBaseRelativePath(Navigation.Uri);

    private List<string> Headings => _palette.FindAll($"{PALETTE} [role=group] > .palette-heading").Select(heading => Plain(heading.TextContent)).ToList();

    private List<string> Names => _palette.FindAll($"{PALETTE} .palette-name").Select(name => Plain(name.TextContent)).ToList();

    public PaletteActionTests()
    {
        Services.AddSingleton<IBrowserClipboard>(_clipboard);
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [MYSELF]);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.Lead | TeamRight.WorkOnProjects)));
        Answer(TO_DO);
    }

    [Theory]
    [InlineData("en", "Task: Set up the rig", "Mark complete", "Mark in progress", "Request approval", "Delete task", "Pages")]
    [InlineData("ar", "المهمة: Set up the rig", "تحديد كمكتملة", "تحديد كقيد التنفيذ", "طلب الموافقة", "حذف المهمة", "الصفحات")]
    public async Task The_actions_of_the_open_task_come_first_with_their_keys(string code, string heading, string complete, string start, string approval, string delete, string pages)
    {
        UseLanguage(code);
        ShowPane();

        await OpenAsync();

        Assert.Equal((heading, pages), (Headings[0], Headings[^1]));
        Assert.Equal(complete, Names[0]);
        Assert.Empty(_palette.FindAll($"{PALETTE} [role=option]")[0].QuerySelectorAll(".palette-keys"));
        Assert.NotEmpty(_palette.FindAll($"{PALETTE} .palette-keys"));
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
    [InlineData("Edit the description", "#task-description")]
    public async Task An_action_that_needs_an_answer_closes_the_palette_and_opens_the_panes_own_control(string action, string opened)
    {
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();
        Assert.Empty(pane.FindAll(opened));

        await PickFirstAsync(action);

        pane.WaitForElement(opened);
        Assert.Equal(1, Elements.DialogsLeft);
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

        pane.WaitForAssertion(() => Assert.Contains($"{dialog}-open", Elements.Pressed));
    }

    [Fact]
    public async Task Delete_asks_first()
    {
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();

        await PickFirstAsync("Delete task");

        pane.WaitForAssertion(() => Assert.Contains(TaskPane.DELETE_ID, Elements.Pressed));
        Assert.Empty(Server.CallsTo<IDeletionService>(service => service.DeleteTaskAsync(0, default)));
    }

    [Theory]
    [InlineData("en", "Give verdict")]
    [InlineData("ar", "تقديم قرار المراجعة")]
    public async Task A_verdict_goes_to_its_form_and_is_not_recorded(string code, string action)
    {
        UseLanguage(code);
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.AnyOne, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(MYSELF)], [MYSELF],
            [new ReviewRoundView(1, DefaultServerAnswers.OMAR, DefaultServerAnswers.POSTED, [])], CanAnswer: true);
        Answer(TO_DO with { Status = WorkStatus.InReview, Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable]) });
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();
        Assert.Equal(action, Names[0]);

        await PickFirstAsync(action);

        Assert.NotNull(pane.Find("#verdict-5-Approve"));
        Assert.Contains("verdict-5-Approve", Elements.Focused);
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.GiveVerdictAsync(default!, default)));
    }

    [Fact]
    public async Task A_decision_goes_to_its_form_and_is_not_recorded()
    {
        DecisionRoundView round = new(1, DefaultServerAnswers.OMAR, MYSELF, "Which colour?", string.Empty, new(DateOnly.FromDateTime(DefaultServerAnswers.POSTED.Date), 2), [], DefaultServerAnswers.POSTED);
        Answer(TO_DO with { DecisionRequests = [new DecisionRequestView(7, 1, false, true, true, false, [round], CanAnswer: true)] });
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();

        await PickFirstAsync("Give decision");

        Assert.NotNull(pane.Find("#decide-answer-7"));
        Assert.Contains("decide-answer-7", Elements.Focused);
        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.DecideAsync(default!, default)));
    }

    [Theory]
    [InlineData("Accept", "accept-task-open")]
    [InlineData("Ask requester", "ask-requester-open")]
    [InlineData("Forward", "forward-task")]
    [InlineData("Merge", "merge-task")]
    [InlineData("Decline", "decline-task-open")]
    public async Task Each_triage_choice_opens_its_control(string action, string button)
    {
        Answer(TO_DO with { Triage = new TriageRights(CanTriage: true, CanClaim: true), Requester = DefaultServerAnswers.OMAR, Assignee = null });
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();

        await PickFirstAsync(action);

        pane.WaitForAssertion(() => Assert.Equal(button, Elements.Pressed[^1]));
        Assert.NotEmpty(pane.FindAll($"#{button}"));
    }

    [Fact]
    public async Task Copy_link_copies_the_tasks_address_and_says_so()
    {
        ShowPane();
        await OpenAsync();

        await PickFirstAsync("Copy task link");

        Assert.EndsWith("projects/1?task=21", Assert.Single(_clipboard.Copied), StringComparison.Ordinal);
        Assert.Equal("Link copied.", Said);
    }

    [Fact]
    public async Task An_action_on_the_highlighted_row_runs_without_opening_the_pane()
    {
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();
        await OpenAsync();
        Assert.Equal(["Task: Set up the rig", "Project: Launch", "Create", "Pages"], Headings);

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

    [Theory]
    [InlineData("en", "Mark complete", "The task has changed since, so nothing was done.")]
    [InlineData("ar", "تحديد كمكتملة", "تغيّرت المهمة في هذه الأثناء، فلم يُنفَّذ شيء.")]
    public async Task An_action_does_nothing_once_the_row_is_no_longer_as_its_name_says(string code, string action, string said)
    {
        UseLanguage(code);
        await ShowRowAsync();
        await OpenAsync();
        Answer(TO_DO with { Status = WorkStatus.Done, IsMilestone = true });

        await PickFirstAsync(action);

        Assert.Equal(said, Said);
        AssertNothingChanged();
    }

    [Theory]
    [InlineData("Mark complete")]
    [InlineData("Mark as milestone")]
    public async Task An_action_does_nothing_once_the_open_task_is_no_longer_as_its_name_says(string action)
    {
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);
        IRenderedComponent<TaskPane> pane = ShowPane();
        await OpenAsync();
        Answer(TO_DO with { Status = WorkStatus.Done, IsMilestone = true });
        await pane.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        await PickFirstAsync(action);

        Assert.Equal("The task has changed since, so nothing was done.", Said);
        AssertNothingChanged();
    }

    [Theory]
    [InlineData("Accept", "accept-task-open")]
    [InlineData("Ask requester", "ask-requester-open")]
    [InlineData("Forward", "forward-task")]
    [InlineData("Merge", "merge-task")]
    [InlineData("Decline", "decline-task-open")]
    public async Task Each_triage_choice_of_a_highlighted_row_opens_its_control_once_its_people_are_read(string action, string button)
    {
        Answer(TO_DO with { Triage = new TriageRights(CanTriage: true, CanClaim: true), Requester = DefaultServerAnswers.OMAR, Assignee = null });
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();
        await OpenAsync();
        await PickFirstAsync(action);
        page.WaitForElement("#task-triage");
        TaskCompletionSource<IReadOnlyList<PersonSummary>> people = Server.HoldNext<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default));

        people.SetResult([MYSELF]);

        page.WaitForAssertion(() => Assert.Equal(button, Elements.Pressed[^1]));
        page.WaitForElement($"#{button}");
        Assert.Empty(Said);
    }

    [Fact]
    public async Task The_actions_of_the_project_and_the_pages_show_while_the_highlighted_task_is_read()
    {
        await ShowRowAsync();
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));

        Task opening = OpenAsync();

        Assert.Equal(["Project: Launch", "Create", "Pages"], Headings);
        Assert.NotEmpty(_palette.FindAll(".palette-waiting"));
        Assert.Empty(_palette.FindAll("[aria-selected=true]"));
        reading.SetResult(TO_DO);
        await opening;
        Assert.Equal(["Task: Set up the rig", "Project: Launch", "Create", "Pages"], Headings);
        Assert.Empty(_palette.FindAll(".palette-waiting"));
    }

    [Fact]
    public async Task Enter_pressed_before_the_highlighted_task_is_read_runs_no_action()
    {
        await ShowRowAsync();
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        Task opening = OpenAsync();
        await PressEnterAsync();

        reading.SetResult(TO_DO);
        await opening;

        AssertNothingChanged();
        Assert.Equal("Mark complete", Names[0]);
        await PressEnterAsync();
        Assert.Equal([WorkStatus.Done], Statuses());
    }

    [Fact]
    public async Task A_task_that_cannot_be_read_leaves_the_actions_of_its_item_in_the_Inbox()
    {
        ShowInbox(InboxView.All);
        await Keyboard.PressAsync(Shortcut.NextRow);
        Server.Refuse<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);

        await OpenAsync();

        Assert.Equal(["Highlighted item", "Create", "Pages"], Headings);
        Assert.Equal(["Archive", "Snooze"], Names.Take(2));
        Assert.Empty(_palette.FindAll(".palette-none"));
    }

    [Fact]
    public async Task An_open_task_that_cannot_be_read_leaves_the_actions_of_the_project()
    {
        ShowKeys();
        Server.Refuse<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);
        IRenderedComponent<ProjectPage> page = ShowProject();
        page.Find("#task-name-21").Click();
        page.WaitForElement("#task-pane");

        await OpenAsync();

        Assert.Equal(["Project: Launch", "Create", "Pages"], Headings);
    }

    [Fact]
    public async Task The_first_action_of_the_project_is_highlighted_while_what_was_opened_last_is_read_though_the_task_cannot_be()
    {
        StubBrowserStorage storage = new();
        storage.Values["hasana.recent.1"] = "hasana:task/118";
        Services.AddSingleton<IBrowserStorage>(storage);
        TaskCompletionSource<IReadOnlyList<PaletteItem>> reading = Server.HoldNext<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default));
        Server.Refuse<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);
        await ShowRowAsync();

        Task opening = OpenAsync();

        Assert.Equal("true", _palette.Find("[id^=palette-act-]").GetAttribute("aria-selected"));
        reading.SetResult([]);
        await opening;
    }

    [Theory]
    [InlineData("en", "Couldn't read everything just now, so something may be missing here.")]
    [InlineData("ar", "تعذّرت قراءة كل شيء الآن، وقد تكون القائمة ناقصة.")]
    public async Task A_task_that_is_never_read_is_said_and_leaves_the_rest(string code, string failed)
    {
        UseLanguage(code);
        ShowInbox(InboxView.All);
        await Keyboard.PressAsync(Shortcut.NextRow);
        Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        Task opening = OpenAsync();
        IReadOnlyList<string> before = Names;
        Assert.NotEmpty(before);

        _clock.Advance(TimeSpan.FromSeconds(11));
        await opening;

        Assert.Equal(before, Names);
        Assert.Empty(_palette.FindAll(".palette-waiting"));
        Assert.Equal(failed, _palette.Find(".palette-none").TextContent.Trim());
    }

    [Fact]
    public async Task What_can_be_created_is_found_while_the_highlighted_task_is_read()
    {
        await ShowRowAsync();
        Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        _ = OpenAsync();

        await SearchAsync("create");

        Assert.Equal(["Create portfolio", "Create project", "Create task"], Names.SkipLast(1));
    }

    [Fact]
    public async Task A_project_that_became_unreadable_while_open_is_no_longer_listed()
    {
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);
        ShowKeys();
        IRenderedComponent<ProjectPage> page = ShowProject();
        Server.Refuse<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), Refusal.UnknownProject);
        await page.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        await OpenAsync();

        Assert.Equal(["Create", "Pages"], Headings);
    }

    [Theory]
    [InlineData("Mark not started", true)]
    [InlineData("Mark complete", false)]
    public async Task An_arrow_is_marked_to_point_the_other_way_in_Arabic(string action, bool isMarked)
    {
        Answer(TO_DO with { Status = WorkStatus.InProgress });
        ShowPane();
        await OpenAsync();

        await SearchAsync(action);

        Assert.Equal(isMarked, _palette.FindAll("[aria-selected=true] .is-directed").Count > 0);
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

        Assert.Equal(["Task: Set up the rig", "Opened recently", "Create", "Pages"], _palette.FindAll(".palette-heading").Select(heading => Plain(heading.TextContent)));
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

        Assert.Equal(new PinSubject(PinKind.Project, DefaultServerAnswers.LAUNCH), Assert.Single(Server.Sent<IPinService, NewPinForm>(service => service.PinAsync(default!, default))).Subject);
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

        Assert.Equal(["Create", "Pages"], Headings);
    }

    [Theory]
    [InlineData("en", "create", "Best match", "Create", new[] { "Create portfolio", "Create project", "Create task" })]
    [InlineData("ar", "إنشاء", "أفضل تطابق", "إنشاء", new[] { "إنشاء محفظة", "إنشاء مشروع", "إنشاء مهمة" })]
    [InlineData("ar", "create", "أفضل تطابق", "إنشاء", new[] { "إنشاء محفظة", "إنشاء مشروع", "إنشاء مهمة" })]
    public async Task Typing_offers_what_can_be_created(string code, string typed, string best, string heading, string[] creates)
    {
        UseLanguage(code);
        ShowKeys();
        await OpenAsync();
        Assert.Equal(heading, Headings[0]);
        Assert.Equal(creates.Order(), Names.Take(3).Order());

        await SearchAsync(typed);

        Assert.Equal([best, heading], Headings);
        Assert.Equal(creates, Names.SkipLast(1));
    }

    [Fact]
    public async Task Nothing_is_created_by_someone_whose_only_team_is_retired()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(team => new TeamRights(null, team.Id == DefaultServerAnswers.ART ? TeamRight.Lead | TeamRight.WorkOnProjects : TeamRight.None)), DefaultServerAnswers.ART));
        ShowKeys();
        await OpenAsync();

        await SearchAsync("create");

        Assert.Empty(Names.SkipLast(1));
    }

    [Theory]
    [InlineData(TeamRight.None, new string[0])]
    [InlineData(TeamRight.WorkOnProjects, new[] { "Create project", "Create task" })]
    [InlineData(TeamRight.Lead | TeamRight.WorkOnProjects, new[] { "Create portfolio", "Create project", "Create task" })]
    public async Task Only_what_the_person_may_create_is_offered(TeamRight right, string[] creates)
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, right)));
        ShowKeys();
        await OpenAsync();

        await SearchAsync("create");

        Assert.Equal(creates, Names.SkipLast(1));
    }

    [Fact]
    public async Task What_can_be_created_waits_for_the_persons_rights()
    {
        TaskCompletionSource<TeamList> reading = Server.HoldNext<ITeamService, TeamList>(service => service.GetTeamsAsync(default));
        ShowKeys();
        Server.Answer<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default), [new PaletteItem { Kind = PaletteKind.Project, Id = 4, Name = "Create the world" }]);
        Task opening = OpenAsync();
        await SearchAsync("create");
        Assert.Equal(["Projects"], Headings);

        reading.SetResult(DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.WorkOnProjects)));
        await opening;

        _palette.WaitForAssertion(() => Assert.Equal(["Best match", "Create"], Headings));
    }

    [Fact]
    public async Task Creating_a_project_opens_its_own_dialog_once()
    {
        ShowKeys();
        await OpenAsync();
        await PickFirstAsync("Create project");

        IRenderedComponent<ProjectsPage> page = RenderSignedIn<ProjectsPage>(ME);

        page.WaitForAssertion(() => Assert.Equal(["create-project-open"], Elements.Pressed));
        Assert.Equal("projects", Address);
    }

    [Fact]
    public async Task Creating_a_portfolio_opens_its_own_dialog_once()
    {
        ShowKeys();
        await OpenAsync();
        await PickFirstAsync("Create portfolio");

        IRenderedComponent<PortfoliosPage> page = RenderSignedIn<PortfoliosPage>(ME);

        page.WaitForAssertion(() => Assert.Equal(["create-portfolio-open"], Elements.Pressed));
        Assert.Equal("portfolios", Address);
    }

    private void AssertNothingChanged()
    {
        Assert.Empty(Statuses());
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetMilestoneAsync(default!, default)));
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal).Trim();

    private protected override void ShowKeys()
    {
        base.ShowKeys();
        _palette = RenderSignedIn<SearchBox>(ME);
    }

    private Task OpenAsync() => _palette.InvokeAsync(_palette.Instance.OpenAsync);

    private async Task SearchAsync(string text)
    {
        Task typing = _palette.Find(FIELD).InputAsync(text);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;
    }

    private Task PressEnterAsync() => _palette.Find("form").SubmitAsync();

    /// <summary>Types <paramref name="text" /> and picks the first entry with Enter.</summary>
    private async Task PickFirstAsync(string text)
    {
        await SearchAsync(text);
        await PressEnterAsync();
    }
}
