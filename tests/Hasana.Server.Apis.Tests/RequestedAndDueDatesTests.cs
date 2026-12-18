using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class RequestedAndDueDatesTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly REQUESTED = new(2026, 12, 20);
    private static readonly DateOnly EARLIER = new(2026, 12, 18);
    private static readonly DateOnly LATER = new(2026, 12, 25);
    private static readonly DateOnly MUCH_LATER = new(2026, 12, 30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _platform;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_platform, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Requested_date_can_be_set_by_any_editor_before_a_requester_exists_then_only_by_the_requester()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");

        await TestWorkspace.AssertRefusedAsync(Refusal.RequestedDateNotAllowed, () =>
            _omar.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = REQUESTED }, Ct));

        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = REQUESTED }, Ct);
        TaskDetail detail = await _mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(REQUESTED, detail.RequestedDate);
        Assert.True(detail.CanEditRequestedDate);

        await _mona.AssignTeamAsync(task, _platform);
        await _lina.AssignAsync(task, _omar.Id);

        TaskDetail asAssignee = await _omar.Tasks.GetTaskAsync(task, Ct);
        Assert.False(asAssignee.CanEditRequestedDate);
        await TestWorkspace.AssertRefusedAsync(Refusal.RequestedDateNotAllowed, () =>
            _omar.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = LATER }, Ct));

        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = null }, Ct);
        Assert.Null((await _mona.Tasks.GetTaskAsync(task, Ct)).RequestedDate);

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskDatesNotChanged, () =>
            _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = REQUESTED }, Ct));
    }

    [Fact]
    public async Task Accepting_defaults_due_date_to_requested_date_and_tells_requester_only_when_they_differ()
    {
        long matching = await _mona.QuickAddAsync(_project, "Matching date");
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = matching, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(matching, _platform);
        await _lina.AssignAsync(matching, _omar.Id);

        TaskDetail matchingDetail = await _mona.Tasks.GetTaskAsync(matching, Ct);
        Assert.Equal(REQUESTED, matchingDetail.DueDate);
        Assert.Equal(REQUESTED, matchingDetail.OriginalDueDate);
        Assert.Equal(0, matchingDetail.ManualPushCount);
        Assert.DoesNotContain(await Inbox(_mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct), item => item.Kind == NoticeKind.DueDateChanged);

        long differing = await _mona.QuickAddAsync(_project, "Differing date");
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = differing, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(differing, _platform);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = differing, PersonId = _omar.Id, DueDate = LATER }, Ct);

        TaskDetail differingDetail = await _mona.Tasks.GetTaskAsync(differing, Ct);
        Assert.Equal(LATER, differingDetail.DueDate);
        Assert.Equal(LATER, differingDetail.OriginalDueDate);
        Assert.Equal(0, differingDetail.ManualPushCount);
        Assert.Contains(await Inbox(_mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct),
            item => item.Kind == NoticeKind.DueDateChanged && item.TaskId == differing);
    }

    [Fact]
    public async Task Accepting_after_hand_off_keeps_first_original_due_date_and_does_not_increment_push_count()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member zayd = await _workspace.AddPersonToAsync("Zayd Ali", (design, TeamRole.Lead));

        long task = await _mona.QuickAddAsync(_project, "Handed off task");
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(task, _platform);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = _omar.Id, DueDate = EARLIER }, Ct);

        await _omar.Tasks.HandOffAsync(new SendToTeamForm { TaskId = task, TeamId = design }, Ct);
        await zayd.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = zayd.Id, DueDate = LATER }, Ct);

        TaskDetail detail = await zayd.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(LATER, detail.DueDate);
        Assert.Equal(EARLIER, detail.OriginalDueDate);
        Assert.Equal(0, detail.ManualPushCount);
    }

    [Fact]
    public async Task Manual_due_date_changes_track_pushes_record_reason_and_notify_requester_and_lead()
    {
        await _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser).ChangeAsync(new OrganisationSettingsForm
        {
            DueDateReasonPresets = ["Waiting on client", "Scope grew"],
        }, Ct);
        TestWorkspace.Member platformLead = await _workspace.AddPersonToAsync("Tariq Lead", (_platform, TeamRole.Lead));

        long task = await _mona.QuickAddAsync(_project, "Manual changes");
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(task, _platform);
        await platformLead.AssignAsync(task, _omar.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () =>
            _mona.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = task, DueDate = LATER }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDueDateReasonPreset, () =>
            _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = task, DueDate = LATER, ReasonPreset = "Made up" }, Ct));

        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm
        {
            TaskId = task,
            DueDate = LATER,
            ReasonPreset = "Waiting on client",
            ReasonText = "Need final copy",
        }, Ct);

        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = task, DueDate = MUCH_LATER }, Ct);
        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = task, DueDate = EARLIER }, Ct);
        await _omar.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = task, DueDate = null }, Ct);

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(task, Ct);
        Assert.Null(detail.DueDate);
        Assert.Equal(REQUESTED, detail.OriginalDueDate);
        Assert.Equal(2, detail.ManualPushCount);

        IReadOnlyList<ActivityView> feed = await _workspace.Server.Api<ITaskActivityService>(_workspace.Admin.Browser).GetActivityAsync(task, Ct);
        Assert.Contains(feed, entry => entry.Kind == ActivityKind.DueDateChanged && entry.Reason == "Waiting on client: Need final copy");

        IReadOnlyList<InboxItemView> requesterInbox = await Inbox(_mona).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct);
        Assert.Equal(4, requesterInbox.Count(item => item.Kind == NoticeKind.DueDateChanged && item.TaskId == task));

        IReadOnlyList<InboxItemView> leadInbox = await Inbox(platformLead).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Single(leadInbox, item => item.Kind == NoticeKind.DueDatePassedRequested && item.TaskId == task);
    }

    [Fact]
    public async Task Direct_assignment_to_another_team_with_due_date_past_requested_notifies_the_new_teams_lead()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member platformLead = await _workspace.AddPersonToAsync("Tariq Lead", (_platform, TeamRole.Lead));
        TestWorkspace.Member designLead = await _workspace.AddPersonToAsync("Zayd Lead", (design, TeamRole.Lead));
        TestWorkspace.Member designMember = await _workspace.AddPersonToAsync("Nadia Member", (design, TeamRole.Member));
        await _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser).SetMemberAsync(
            new MembershipForm { TeamId = design, PersonId = _omar.Id, Role = TeamRole.Dispatcher }, Ct);

        long task = await _mona.QuickAddAsync(_project, "Cross-team assign");
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(task, _platform);
        await platformLead.AssignAsync(task, _omar.Id);

        await _omar.Tasks.AssignTaskAsync(new AssignTaskForm
        {
            TaskId = task,
            PersonId = designMember.Id,
            TeamId = design,
            DueDate = LATER,
        }, Ct);

        Assert.DoesNotContain(await Inbox(platformLead).GetItemsAsync(InboxQueue.Activity, Ct),
            item => item.Kind == NoticeKind.DueDatePassedRequested && item.TaskId == task);
        Assert.Single(await Inbox(designLead).GetItemsAsync(InboxQueue.Activity, Ct),
            item => item.Kind == NoticeKind.DueDatePassedRequested && item.TaskId == task);
    }

    [Fact]
    public async Task Project_list_filters_and_sorts_by_original_due_date_and_manual_push_count()
    {
        long first = await _mona.QuickAddAsync(_project, "First");
        long second = await _mona.QuickAddAsync(_project, "Second");
        long third = await _mona.QuickAddAsync(_project, "Third");

        await _mona.AssignAsync(first, _mona.Id);
        await _mona.AssignAsync(second, _mona.Id);
        await _mona.AssignAsync(third, _mona.Id);

        await _mona.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = first, DueDate = LATER }, Ct);
        await _mona.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = second, DueDate = EARLIER }, Ct);
        await _mona.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = second, DueDate = REQUESTED }, Ct);
        await _mona.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = second, DueDate = MUCH_LATER }, Ct);

        ProjectDetail pushedOnly = await _mona.Projects.GetProjectAsync(new ProjectQuery
        {
            ProjectId = _project,
            MinManualPushCount = 1,
        }, Ct);
        Assert.Equal([second], pushedOnly.Sections[0].Tasks.Select(row => row.Id).ToArray());

        ProjectDetail inRange = await _mona.Projects.GetProjectAsync(new ProjectQuery
        {
            ProjectId = _project,
            OriginalDueFrom = EARLIER,
            OriginalDueTo = EARLIER,
        }, Ct);
        Assert.Equal([second], inRange.Sections[0].Tasks.Select(row => row.Id).ToArray());

        ProjectDetail sortedByOriginal = await _mona.Projects.GetProjectAsync(new ProjectQuery
        {
            ProjectId = _project,
            Sort = TaskSort.OriginalDueDate,
        }, Ct);
        Assert.Equal([second, first, third], sortedByOriginal.Sections[0].Tasks.Select(row => row.Id).ToArray());

        ProjectDetail sortedByPushes = await _mona.Projects.GetProjectAsync(new ProjectQuery
        {
            ProjectId = _project,
            Sort = TaskSort.ManualPushCount,
        }, Ct);
        Assert.Equal([second, first, third], sortedByPushes.Sections[0].Tasks.Select(row => row.Id).ToArray());
    }

    [Fact]
    public async Task Direct_assignment_outside_Intake_enforces_due_date_permissions_and_closed_task_guard()
    {
        TestWorkspace.Member artTeammate = await _workspace.AddPersonToAsync("Huda Art", (_art, TeamRole.Member));
        long task = await _mona.QuickAddAsync(_project, "Project task");
        await _mona.AssignAsync(task, _mona.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () =>
            artTeammate.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = artTeammate.Id, DueDate = LATER }, Ct));

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskDatesNotChanged, () =>
            _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = artTeammate.Id, DueDate = LATER }, Ct));
    }

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);
}
