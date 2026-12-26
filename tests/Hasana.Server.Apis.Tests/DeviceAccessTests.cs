using Hasana.Application.Calendar;
using Hasana.Application.HomePages;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.RemoteService;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Apis.Tests;

/// <summary>That a list just stored on a device loses the names its owner may no longer read once the device checks, whatever took them out of reach.</summary>
public sealed class DeviceAccessTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string PROJECT_NAME = "Zeppelin programme";
    private const string TASK_NAME = "Quasar sketch";

    private static readonly string ACTIVE_PROJECTS = RemoteRoutes.RouteOf(nameof(IProjectService), nameof(IProjectService.GetActiveProjectsAsync));
    private static readonly string MY_TASKS = RemoteRoutes.RouteOf(nameof(IMyWorkService), nameof(IMyWorkService.GetMyTasksAsync));
    private static readonly string INBOX = RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetItemsAsync));
    private static readonly string SNOOZED = RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetSnoozedAsync));
    private static readonly string ARCHIVED = RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetArchivedAsync));
    private static readonly string INTAKE = RemoteRoutes.RouteOf(nameof(IIntakeService), nameof(IIntakeService.GetIntakeAsync));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtAndEngineeringCast _cast = null!;
    private TestDevice _device = null!;
    private long _project;

    private IInboxService Inbox => _device.Api<IInboxService>();

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartIsolatedAsync(postgres), new ArtAndEngineeringCast.Seats(TeamRole.Lead, TeamRole.Dispatcher));
        _project = await _cast.Mona.CreateProjectAsync(PROJECT_NAME, _cast.ArtId);
        _device = new TestDevice(_cast.Workspace.Server, _cast.Omar.Browser);
    }

    public async ValueTask DisposeAsync()
    {
        await _device.DisposeAsync();
        await _cast.DisposeAsync();
    }

    [Fact]
    public void Every_list_that_is_kept_by_its_ids_is_tried_here_or_names_nothing()
    {
        string[] namingNothing =
        [
            RemoteRoutes.RouteOf(nameof(IInboxService), nameof(IInboxService.GetQueuesAsync)),
            RemoteRoutes.RouteOf(nameof(IHomePageService), nameof(IHomePageService.GetArrangementAsync)),
            RemoteRoutes.RouteOf(nameof(IWorkingCalendarService), nameof(IWorkingCalendarService.GetCalendarSettingsAsync)),
            RemoteRoutes.RouteOf(nameof(ITeamService), nameof(ITeamService.GetTeamsAsync)),
        ];

        Assert.Equal(NamedItems.NAMED.Keys.Order(), namingNothing.Concat([ACTIVE_PROJECTS, MY_TASKS, INBOX, SNOOZED, ARCHIVED, INTAKE]).Order());
    }

    [Fact]
    public async Task A_project_made_private_goes_from_every_list_that_names_it()
    {
        foreach (string name in new[] { "Ink", "Paint", "Frame" })
            await AssignToOmarAsync(await _cast.Mona.QuickAddAsync(_project, name));

        await PutTwoAwayAsync();

        await AssertGoneAsync(new Stored(PROJECT_NAME, [ARCHIVED, INBOX, SNOOZED, MY_TASKS, ACTIVE_PROJECTS]), () => HideAsync(_project));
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
        await AssertGoneAsync(new Stored("\\u0022members\\u0022:[{", [INTAKE]), () => _cast.Lina.Teams.SetMemberAsync(new MembershipForm { TeamId = _cast.EngineeringId, PersonId = _cast.Omar.Id, Role = TeamRole.Member }, Ct));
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

    /// <summary>Stores every list, has <paramref name="lose" /> take what <paramref name="stored" /> tells of out of reach, and checks at once that no stored list holds it any more.</summary>
    private async Task AssertGoneAsync(Stored stored, Func<Task> lose)
    {
        await _device.Store.RefreshAsync();
        await Inbox.GetSnoozedAsync(Ct);
        await Inbox.GetArchivedAsync(Ct);
        await _device.Api<ITeamService>().GetTeamsAsync(Ct);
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
        await _cast.Lina.AssignAsync(taskId, _cast.Omar.Id);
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

    /// <summary>A text and the routes of the lists that hold it at first, in order.</summary>
    private sealed record Stored(string Text, string[] Routes);
}
