using Hasana.Application.Activity;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Pins;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.RemoteService;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Apis.Tests;

/// <summary>That what a device just stored loses the names its owner may no longer read once the device checks, whatever took them out of reach.</summary>
public sealed class DeviceAccessTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string PROJECT_NAME = "Zeppelin programme";
    private const string TASK_NAME = "Quasar sketch";

    private static readonly string ACTIVE_PROJECTS = RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetActiveProjectsAsync));
    private static readonly string WORKED_PROJECTS = RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetWorkedProjectsAsync));
    private static readonly string MY_TASKS = RemoteRoutes.RouteOf(nameof(IMyWorkService), nameof(IMyWorkService.GetMyTasksAsync));
    private static readonly string INBOX = RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetItemsAsync));
    private static readonly string SNOOZED = RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetSnoozedAsync));
    private static readonly string ARCHIVED = RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetArchivedAsync));
    private static readonly string PROJECT = RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetProjectAsync));
    private static readonly string OVERVIEW = RemoteRoutes.RouteOf(nameof(IProjectOverviewService), nameof(IProjectOverviewService.GetOverviewAsync));
    private static readonly string UPDATES = RemoteRoutes.RouteOf(nameof(IStatusUpdateService), nameof(IStatusUpdateService.GetStatusUpdatesAsync));
    private static readonly string DECISIONS = RemoteRoutes.RouteOf(nameof(IRecordedDecisionService), nameof(IRecordedDecisionService.GetForTaskAsync));
    private static readonly string TASK = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync));
    private static readonly string COMMENTS = RemoteRoutes.RouteOf(nameof(ICommentService), nameof(ICommentService.GetCommentsAsync));
    private static readonly string ACTIVITY = RemoteRoutes.RouteOf(nameof(ITaskActivityService), nameof(ITaskActivityService.GetLatestActivityAsync));
    private static readonly string INTAKE = RemoteRoutes.RouteOf(nameof(IIntakeService), nameof(IIntakeService.GetIntakeAsync));
    private static readonly string PINS = RemoteRoutes.RouteOf(nameof(IPinService), nameof(IPinService.GetPinsAsync));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtAndEngineeringCast _cast = null!;
    private TestDevice _device = null!;
    private long _project;

    private IInboxService Inbox => _device.Api<IInboxService>();

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres), new ArtAndEngineeringCast.Seats(TeamRole.Lead, TeamRole.Dispatcher));
        _project = await _cast.Mona.CreateProjectAsync(PROJECT_NAME, _cast.ArtId);
        _device = new TestDevice(_cast.Workspace.Server, _cast.Omar.Browser);
        await _device.Api<ISignInService>().GetStateAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _device.DisposeAsync();
        await _cast.DisposeAsync();
    }

    [Fact]
    public void Every_answer_that_is_kept_by_its_ids_is_tried_here_or_names_nothing()
    {
        string[] namingNothing =
        [
            RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetQueuesAsync)),
            RemoteRoutes.RouteOf(nameof(IHomePageService), nameof(IHomePageService.GetArrangementAsync)),
            RemoteRoutes.RouteOf(nameof(IWorkingCalendarService), nameof(IWorkingCalendarService.GetCalendarSettingsAsync)),
            RemoteRoutes.RouteOf(nameof(ITeamService), nameof(ITeamService.GetTeamsAsync)),
            RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetAssignableAsync)),
            RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetDestinationsAsync)),
        ];

        Assert.Equal(NamedItems.NAMED.Keys.Order(), namingNothing.Concat([ACTIVE_PROJECTS, WORKED_PROJECTS, MY_TASKS, INBOX, SNOOZED, ARCHIVED, INTAKE, PROJECT, OVERVIEW, UPDATES, TASK, COMMENTS, ACTIVITY, DECISIONS, PINS]).Order());
    }

    [Fact]
    public async Task A_project_made_private_goes_from_every_list_that_names_it()
    {
        foreach (string name in new[] { "Ink", "Paint", "Frame" })
            await AssignToOmarAsync(await _cast.Mona.QuickAddAsync(_project, name));

        await PutTwoAwayAsync();

        await AssertGoneAsync(new Stored(PROJECT_NAME, [ARCHIVED, INBOX, SNOOZED, MY_TASKS, ACTIVE_PROJECTS]), () => HideAsync(_project));
    }

    [Fact]
    public async Task A_pinned_project_made_private_goes_from_the_menu()
    {
        await _cast.Omar.Pins.PinAsync(NewPinForm.OfProject(_project), Ct);

        await AssertGoneAsync(new Stored(PROJECT_NAME, [PINS, ACTIVE_PROJECTS]), () => HideAsync(_project));
    }

    [Fact]
    public async Task A_private_project_goes_from_the_projects_worked_on_once_the_person_leaves_its_team()
    {
        await _cast.Mona.Teams.SetMemberAsync(new MembershipForm { TeamId = _cast.ArtId, PersonId = _cast.Omar.Id, Role = TeamRole.Member }, Ct);
        await HideAsync(_project);

        await AssertGoneAsync(new Stored(PROJECT_NAME, [ACTIVE_PROJECTS, WORKED_PROJECTS]), () => _cast.Mona.Teams.RemoveMemberAsync(_cast.ArtId, _cast.Omar.Id, Ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_task_out_of_reach_goes_from_every_part_of_the_Inbox(bool isMoved)
    {
        List<long> tasks = [];
        foreach (string number in new[] { "one", "two", "three" })
        {
            long task = await _cast.Mona.QuickAddAsync(_project, $"{TASK_NAME} {number}");
            await AssignToOmarAsync(task);
            tasks.Add(task);
        }

        await PutTwoAwayAsync();
        foreach (long task in tasks)
        {
            await _cast.Lina.AssignAsync(task, _cast.Lina.Id);
            await _cast.Lina.HandOffAsync(task, _cast.ArtId);
            await _cast.Omar.Followers.UnfollowTaskAsync(task, Ct);
        }

        await AssertGoneAsync(new Stored(TASK_NAME, [ARCHIVED, INBOX, SNOOZED, MY_TASKS]), () => isMoved ? MoveOutOfReachAsync(tasks) : HideAsync(_project));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_blocking_task_out_of_reach_goes_from_My_Tasks(bool isMoved)
    {
        long blocking = await _cast.Mona.QuickAddAsync(_project, TASK_NAME);
        long blocked = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink");
        await AssignToOmarAsync(blocked);
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser)
            .SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking, Direction = DependencyDirection.BlockedBy }, Ct);

        await AssertGoneAsync(new Stored(TASK_NAME, [MY_TASKS]), () => isMoved ? MoveOutOfReachAsync([blocking]) : HideAsync(_project));
    }

    [Fact]
    public async Task Member_loads_go_from_an_Intake_the_person_no_longer_triages()
    {
        await AssertGoneAsync(new Stored("\"members\":[{", [INTAKE]), () => _cast.Lina.Teams.SetMemberAsync(new MembershipForm { TeamId = _cast.EngineeringId, PersonId = _cast.Omar.Id, Role = TeamRole.Member }, Ct));
    }

    [Fact]
    public async Task A_task_out_of_reach_goes_from_an_Intake()
    {
        long task = await _cast.Mona.QuickAddAsync(_project, TASK_NAME);
        await _cast.Mona.AssignTeamAsync(task, _cast.EngineeringId);

        await AssertGoneAsync(new Stored(TASK_NAME, [INBOX, INTAKE]), async () =>
        {
            await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = _cast.ArtId }, Ct);
            await HideAsync(_project);
        });
    }

    [Fact]
    public async Task The_other_project_of_a_task_goes_from_the_copies_about_the_task()
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink");
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _project }, Ct);
        await CommentAsync(task, $"See [Zeppelin](hasana:project/{_project})");

        await AssertGoneFromPaneAsync(new Stored(PROJECT_NAME, [COMMENTS, ACTIVITY, TASK]) { TaskId = task }, () => HideAsync(_project));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_blocking_related_or_mentioned_task_out_of_reach_goes_from_the_copies_about_a_task(bool isMoved)
    {
        long other = await _cast.Mona.QuickAddAsync(_project, TASK_NAME);
        long[] tasks = await Task.WhenAll(new[] { "Blocked", "Related", "Mentioning" }.Select(name => _cast.Mona.QuickAddAsync(_cast.ProjectId, name)));
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser)
            .SetDependencyAsync(new DependencyForm { TaskId = tasks[0], OtherTaskId = other, Direction = DependencyDirection.BlockedBy }, Ct);
        await _cast.Workspace.Server.Api<IRelatedTaskService>(_cast.Mona.Browser).RelateAsync(new RelateTaskForm { TaskId = tasks[1], RelatedId = other }, Ct);
        await CommentAsync(tasks[2], $"See [Quasar](hasana:task/{other})");
        foreach (long task in tasks)
            await OpenPaneAsync(task);

        await AssertGoneFromPaneAsync(new Stored(TASK_NAME, [COMMENTS, ACTIVITY, TASK]) { TaskId = tasks[0] }, () => isMoved ? MoveOutOfReachAsync([other]) : HideAsync(_project));
        Assert.All(tasks, task => Assert.True(_device.Holds(TASK, task)));
    }

    [Fact]
    public async Task A_task_moved_out_of_reach_goes_from_the_copy_of_the_project_it_was_in()
    {
        long task = await _cast.Mona.QuickAddAsync(_project, TASK_NAME);
        await _device.Api<IProjectService>().GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct);

        await AssertGoneFromPaneAsync(new Stored(TASK_NAME, [PROJECT]) { TaskId = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink") }, () => MoveOutOfReachAsync([task]));
    }

    [Fact]
    public async Task What_a_project_and_its_Status_update_mention_and_a_decision_of_another_project_go_from_the_copies()
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink");
        string mention = $"See [Zeppelin](hasana:project/{_project})";
        await _cast.Workspace.Server.Api<IProjectOverviewService>(_cast.Mona.Browser).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _cast.ProjectId, Description = mention }, Ct);
        await _cast.Workspace.Server.Api<IStatusUpdateService>(_cast.Mona.Browser)
            .PostAsync(new NewStatusUpdateForm { ProjectId = _cast.ProjectId, Value = StatusUpdateValue.OnTrack, Title = "May", CurrentProgress = mention }, Ct);
        await _cast.Workspace.Server.Api<IRecordedDecisionService>(_cast.Mona.Browser).RecordAsync(
            new RecordDecisionForm { ProjectId = _project, What = PROJECT_NAME, Why = "Cost", DeciderIds = [_cast.Mona.Id], TaskIds = [task], DecidedOn = DateOnly.FromDateTime(HasanaServer.START.UtcDateTime) }, Ct);
        await _device.Api<IProjectOverviewService>().GetOverviewAsync(_cast.ProjectId, Ct);
        await _device.Api<IStatusUpdateService>().GetStatusUpdatesAsync(_cast.ProjectId, Ct);
        await _device.Api<IRecordedDecisionService>().GetForTaskAsync(task, Ct);

        await AssertGoneFromPaneAsync(new Stored(PROJECT_NAME, [OVERVIEW, DECISIONS, UPDATES, ACTIVITY]) { TaskId = task }, () => HideAsync(_project));
    }

    /// <summary>Has Omar's device open the pane of its task and <paramref name="lose" /> take what <paramref name="stored" /> tells of out of reach, and checks that no copy holds it any more while the pane still opens.</summary>
    private async Task AssertGoneFromPaneAsync(Stored stored, Func<Task> lose)
    {
        await OpenPaneAsync(stored.TaskId);
        await _device.Store.RefreshAsync();
        Assert.Equal(stored.Routes, _device.ItemsHolding(stored.Text));
        Assert.False(await _device.Store.CheckAsync());

        await lose();

        Assert.True(await _device.Store.CheckAsync());
        Assert.Empty(_device.ItemsHolding(stored.Text));
        await _device.Store.RefreshAsync();
        Assert.Empty(_device.ItemsHolding(stored.Text));
        Assert.True(_device.Holds(TASK, stored.TaskId));
        Assert.False(await _device.Store.CheckAsync());
    }

    private async Task OpenPaneAsync(long taskId)
    {
        await _device.Api<ITaskService>().GetTaskAsync(taskId, Ct);
        await _device.Api<ICommentService>().GetCommentsAsync(taskId, Ct);
        await _device.Api<ITaskActivityService>().GetLatestActivityAsync(taskId, Ct);
    }

    private Task CommentAsync(long taskId, string body) => _cast.Workspace.Server.Api<ICommentService>(_cast.Mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = taskId, Body = body }, Ct);

    /// <summary>Stores every list, has <paramref name="lose" /> take what <paramref name="stored" /> tells of out of reach, and checks at once that no stored list holds it any more.</summary>
    private async Task AssertGoneAsync(Stored stored, Func<Task> lose)
    {
        await _device.Store.RefreshAsync();
        await Inbox.GetSnoozedAsync(Ct);
        await Inbox.GetArchivedAsync(Ct);
        await _device.Api<ITeamService>().GetTeamsAsync(Ct);
        await _device.Api<IProjectService>().GetWorkedProjectsAsync(Ct);
        await _device.Api<IPinService>().GetPinsAsync(Ct);
        await _device.Api<IIntakeService>().GetIntakeAsync(new IntakeQuery { TeamId = _cast.EngineeringId }, Ct);
        Assert.Equal(stored.Routes, _device.ListsHolding(stored.Text));
        Assert.False(await _device.Store.CheckAsync());

        await lose();
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.True(await _device.Store.CheckAsync());
        await _device.Store.RefreshAsync();
        Assert.Empty(_device.ListsHolding(stored.Text));
    }

    /// <summary>Snoozes one of the items assigned to Omar and archives another.</summary>
    private async Task PutTwoAwayAsync()
    {
        await _device.Store.RefreshAsync();
        IReadOnlyList<InboxItemView> items = await Inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct);
        await Inbox.SnoozeAsync(new InboxRowPick(items[0].Id, false), SnoozePeriod.OneWeek);
        await Inbox.ArchiveAsync(items[1].Id);
    }

    /// <summary>Sends the task to Engineering, whose lead gives it to Omar.</summary>
    private async Task AssignToOmarAsync(long taskId)
    {
        await _cast.Mona.AssignTeamAsync(taskId, _cast.EngineeringId);
        await _cast.Lina.AcceptAsync(taskId, _cast.Omar.Id);
    }

    private Task HideAsync(long projectId) => _cast.Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = projectId, Visibility = ItemVisibility.Private }, Ct);

    /// <summary>Moves the tasks from the project everybody reads to one only Art does.</summary>
    private async Task MoveOutOfReachAsync(IReadOnlyList<long> taskIds)
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Backroom", (_cast.ArtId, ItemVisibility.Private));
        foreach (long taskId in taskIds)
        {
            await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = taskId, ProjectId = hidden }, Ct);
            await _cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = taskId, ProjectId = _project }, Ct);
        }
    }

    /// <summary>A text and the routes of the copies that hold it at first, in order.</summary>
    private sealed record Stored(string Text, string[] Routes)
    {
        /// <summary>The task whose pane still opens afterwards.</summary>
        public long TaskId { get; init; }
    }
}
