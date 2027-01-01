using System.Net;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Projects;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class MilestoneTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 3;
    private static readonly DateOnly TODAY = new(2027, 3, 10);
    private static readonly DateOnly DUE = new(2027, 3, 20);
    private static readonly DateOnly MOVED = new(2027, 4, 5);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private TestWorkspace.Member _huda = null!;
    private long _task;

    /// <summary>Lina leads Studio, above Art; Sami leads Art, Dina dispatches it, Mona and Huda work in it and Mona owns the project, where Mona added a task.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Member));
        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ship the beta");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Anyone_who_may_change_a_task_marks_it_a_Milestone_and_back_and_others_are_refused()
    {
        Assert.True((await DetailAsync(_huda, _task)).CanMarkMilestone);
        Assert.False((await DetailAsync(_cast.Omar, _task)).CanMarkMilestone);

        await MarkAsync(_huda, _task);
        Assert.True((await DetailAsync(_cast.Omar, _task)).IsMilestone);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => UnmarkAsync(_cast.Omar, _task));

        await UnmarkAsync(_cast.Sami, _task);
        Assert.False((await DetailAsync(_cast.Omar, _task)).IsMilestone);
        Assert.Equal([ActivityKind.MilestoneUnmarked, ActivityKind.MilestoneMarked],
            (await ActivityAsync(_cast.Omar, _task)).Where(entry => entry.Kind is ActivityKind.MilestoneMarked or ActivityKind.MilestoneUnmarked).Select(entry => entry.Kind));
        Assert.Equal([ProjectActivityKind.MilestoneUnmarked, ProjectActivityKind.MilestoneMarked],
            (await ProjectActivityAsync()).Where(IsMilestoneEntry).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task Only_a_Delivery_project_owns_a_Milestone_though_a_Backlog_may_list_one()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);
        long chore = await _cast.Mona.QuickAddAsync(backlog, "Sweep the studio");

        await TestWorkspace.AssertRefusedAsync(Refusal.MilestoneNeedsDeliveryProject, () => MarkAsync(_cast.Mona, chore));
        Assert.False((await DetailAsync(_cast.Mona, chore)).CanMarkMilestone);

        await MarkAsync(_cast.Mona, _task);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = backlog }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.MilestoneNeedsDeliveryProject,
            () => _cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = _cast.ProjectId }, Ct));

        Assert.Equal(_cast.ProjectId, (await DetailAsync(_cast.Mona, _task)).ProjectId);
    }

    [Fact]
    public async Task Marking_drops_the_Start_date_the_pause_and_the_Original_due_date_and_keeps_the_assignment()
    {
        await Tasks(_cast.Sami).AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _huda.Id, DueDate = DUE }, Ct);
        await Dates(_cast.Sami).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED), Ct);
        await Dates(_cast.Sami).ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, DUE), Ct);
        await _cast.Workspace.PauseAsync(_task);

        await MarkAsync(_cast.Mona, _task);

        TaskDetail marked = await DetailAsync(_cast.Mona, _task);
        Assert.Equal((_huda.Id, MOVED, null, null, null), (marked.Assignee!.Id, marked.DueDate, marked.StartDate, marked.OriginalDueDate, marked.Pause));
        Assert.False(marked.CanEditStartDate);
        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateNotOnMilestone, () => Dates(_cast.Sami).ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, DUE), Ct));
    }

    [Fact]
    public async Task Marking_a_task_waiting_in_another_team_s_Intake_gives_it_to_the_owning_team()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.StudioId);
        Assert.Equal(_cast.StudioId, (await DetailAsync(_cast.Mona, _task)).AssigneeTeam!.Id);

        await MarkAsync(_cast.Mona, _task);

        TaskDetail marked = await DetailAsync(_cast.Mona, _task);
        Assert.Equal((_cast.ArtId, null), (marked.AssigneeTeam?.Id, marked.Assignee));
        Assert.DoesNotContain(_task, await FindAsync(InIntake()));
    }

    [Fact]
    public async Task A_Milestone_given_to_a_team_with_no_person_belongs_to_it_without_landing_in_its_Intake()
    {
        await MarkAsync(_cast.Mona, _task);
        int landedBefore = await LandedAsync(_cast.Sami);

        await Tasks(_cast.Mona).AssignTaskAsync(new AssignTaskForm { TaskId = _task, TeamId = _cast.ArtId }, Ct);

        TaskDetail given = await DetailAsync(_cast.Mona, _task);
        Assert.Equal((_cast.ArtId, null, true), (given.AssigneeTeam?.Id, given.Assignee, given.IsMilestone));
        Assert.DoesNotContain(_task, await FindAsync(InIntake()));
        Assert.Equal(landedBefore, await LandedAsync(_cast.Sami));
    }

    [Fact]
    public async Task An_agent_s_new_Milestone_requested_of_a_team_belongs_to_it_without_landing_in_its_Intake()
    {
        await using McpClient agent = await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(BrowserOf(_cast.Mona))).AccessToken);
        int landedBefore = await LandedAsync(_cast.Sami);

        long created = (await agent.ReadAsync<CreatedItem>("create_task",
            new { task = new { projectId = _cast.ProjectId, name = "Open the doors", dueDate = "2027-03-25", isMilestone = true, requestToTeamId = _cast.ArtId } })).Id;

        TaskDetail given = await DetailAsync(_cast.Mona, created);
        Assert.Equal((_cast.ArtId, null, true, new DateOnly(2027, 3, 25)), (given.AssigneeTeam?.Id, given.Assignee, given.IsMilestone, given.DueDate!.Value));
        Assert.DoesNotContain(created, await FindAsync(InIntake()));
        Assert.Equal(landedBefore, await LandedAsync(_cast.Sami));
    }

    [Fact]
    public async Task Unmarking_a_Milestone_with_a_team_and_no_person_lands_it_in_that_team_s_Intake()
    {
        await MarkAsync(_cast.Mona, _task);
        await Tasks(_cast.Mona).AssignTaskAsync(new AssignTaskForm { TaskId = _task, TeamId = _cast.ArtId }, Ct);
        int landedBefore = await LandedAsync(_cast.Sami);

        await UnmarkAsync(_cast.Mona, _task);

        Assert.Contains(_task, await FindAsync(InIntake()));
        Assert.Equal(landedBefore + 1, await LandedAsync(_cast.Sami));
    }

    [Fact]
    public async Task Deleting_the_owning_project_passes_a_Milestone_to_a_Delivery_project_that_lists_it_before_a_lower_numbered_Backlog()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);
        long delivery = await _cast.Mona.CreateProjectAsync("Launch", _cast.ArtId);
        await MarkAsync(_cast.Mona, _task);
        await HomeAsync(backlog);
        await HomeAsync(delivery);

        await Deletion(_cast.Sami).DeleteProjectAsync(_cast.ProjectId, Ct);

        TaskDetail passed = await DetailAsync(_cast.Mona, _task);
        Assert.Equal((delivery, true), (passed.ProjectId, passed.IsMilestone));
    }

    [Fact]
    public async Task Deleting_the_owning_project_unmarks_a_Milestone_only_a_Backlog_lists_recorded_in_its_history_and_the_Backlog_s_activity()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);
        await MarkAsync(_cast.Mona, _task);
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await HomeAsync(backlog);

        await Deletion(_cast.Sami).DeleteProjectAsync(_cast.ProjectId, Ct);

        TaskDetail passed = await DetailAsync(_cast.Mona, _task);
        Assert.Equal((backlog, false, DUE), (passed.ProjectId, passed.IsMilestone, passed.OriginalDueDate!.Value));
        Assert.Equal(_cast.Sami.Id, (await ActivityAsync(_cast.Mona, _task)).First(entry => entry.Kind == ActivityKind.MilestoneUnmarked).Actor.Id);
        Assert.Equal(["Ship the beta"],
            (await Overview(_cast.Mona).GetActivityAsync(backlog, Ct)).Where(entry => entry.Kind == ProjectActivityKind.MilestoneUnmarked).Select(entry => entry.ToLabelOrName));
    }

    [Fact]
    public async Task Purging_with_no_session_or_restoring_hands_a_Milestone_to_a_Backlog_only_unmarked_as_whoever_deleted_the_project()
    {
        TestWorkspace.Member admin = await _cast.Workspace.AddAdminAsync("Amal Admin");
        long purged = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Lock the script");
        long restored = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Cast the voices");
        long backlog = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);
        long other = await _cast.Mona.CreateBacklogAsync("Errands", _cast.ArtId);
        foreach (long milestone in new[] { _task, purged, restored })
            await MarkAsync(_cast.Mona, milestone);

        await HomeAsync(backlog, purged);
        await HomeAsync(other, restored);
        await HomeAsync(backlog, _task);
        await Deletion(_cast.Sami).DeleteProjectAsync(backlog, Ct);
        await Deletion(_cast.Sami).DeleteProjectAsync(other, Ct);
        await Deletion(_cast.Sami).DeleteProjectAsync(_cast.ProjectId, Ct);

        await Deletion(admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = other }, Ct);
        Assert.Equal((other, false), await OwnerAsync(restored));

        await using (AsyncServiceScope job = _cast.Workspace.Server.Services.CreateAsyncScope())
            Assert.True(await job.ServiceProvider.GetRequiredService<IDeletedKinds>().Of(DeletedKind.Project).PurgeAsync(new PurgeTarget(_cast.ProjectId, _cast.Workspace.Server.Clock.GetUtcNow()), Ct));

        Assert.Equal((backlog, false), await OwnerAsync(_task));
        Assert.Equal((backlog, false), await OwnerAsync(purged));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal([_cast.Sami.Id, _cast.Sami.Id],
            await db.TaskActivities.Where(entry => (entry.TaskId == _task || entry.TaskId == purged) && entry.Kind == ActivityKind.MilestoneUnmarked).Select(entry => entry.ActorId).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_Milestone_s_date_is_plain_and_unmarking_makes_it_the_Due_date_and_Original_due_date_with_no_push()
    {
        await _cast.Mona.AssignAsync(_task, _huda.Id);
        await MarkAsync(_cast.Mona, _task);

        DateChangeResult set = await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        DateChangeResult moved = await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED), Ct);

        Assert.True(set.IsMilestone && moved.IsMilestone);
        TaskDetail plain = await DetailAsync(_cast.Mona, _task);
        Assert.Equal((MOVED, null, 0, 0), (plain.DueDate, plain.OriginalDueDate, plain.PushCount, plain.ShiftPushCount));
        Assert.Equal([MOVED.ToString("O"), DUE.ToString("O")],
            (await ActivityAsync(_cast.Mona, _task)).Where(entry => entry.Kind == ActivityKind.MilestoneDateChanged).Select(entry => entry.To));
        Assert.Equal(
        [
            (ProjectActivityKind.MilestoneMoved, (DateOnly?)DUE, (DateOnly?)MOVED),
            (ProjectActivityKind.MilestoneMoved, null, DUE),
        ], (await ProjectActivityAsync()).Where(entry => entry.Kind == ProjectActivityKind.MilestoneMoved).Select(entry => (entry.Kind, entry.FromDate, entry.ToDate)));

        await UnmarkAsync(_cast.Mona, _task);

        TaskDetail task = await DetailAsync(_cast.Mona, _task);
        Assert.Equal((MOVED, MOVED, 0), (task.DueDate, task.OriginalDueDate, task.PushCount));
    }

    [Fact]
    public async Task Undoing_a_Milestone_s_date_change_erases_its_entry_in_the_Project_activity()
    {
        await MarkAsync(_cast.Mona, _task);

        DateChangeResult moved = await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await Dates(_huda).UndoDateChangeAsync(moved.UndoToken!.Value, Ct);

        Assert.Null((await DetailAsync(_cast.Mona, _task)).DueDate);
        Assert.DoesNotContain(await ProjectActivityAsync(), entry => entry.Kind == ProjectActivityKind.MilestoneMoved);
    }

    [Fact]
    public async Task A_Milestone_is_reached_by_completion_or_by_Work_review_sign_off_and_both_are_in_the_Project_activity()
    {
        long review = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sign off the art");
        await _cast.Mona.AssignAsync(_task, _cast.Mona.Id);
        await MarkAsync(_cast.Mona, _task);
        await MarkAsync(_cast.Mona, review);

        await Tasks(_cast.Mona).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await _cast.Workspace.ApproveAsync(review, (_cast.Mona, _cast.Sami));

        Assert.Equal(
        [
            (_cast.Sami.Id, "Sign off the art"),
            (_cast.Mona.Id, "Ship the beta"),
        ], (await ProjectActivityAsync()).Where(entry => entry.Kind == ProjectActivityKind.MilestoneReached).Select(entry => (entry.Actor.Id, entry.ToLabelOrName)));
        ProgressSnapshot progress = await StatusUpdates(_cast.Mona).GetProgressAsync(_cast.ProjectId, Ct);
        Assert.Equal((2, 2), (progress.MilestoneCount, progress.ReachedMilestoneCount));
    }

    [Fact]
    public async Task The_Overview_and_a_Status_update_snapshot_show_progress_and_the_next_Milestones_by_date()
    {
        long late = await MilestoneAsync("Lock the script", TODAY.AddDays(-1));
        long next = await MilestoneAsync("Open the doors", DUE);
        long reached = await MilestoneAsync("Cast the voices", TODAY.AddDays(-5));
        long undated = await MilestoneAsync("Launch", null);
        await Tasks(_cast.Mona).SetStatusAsync(new TaskStatusForm { TaskId = reached, Status = WorkStatus.Done }, Ct);

        ProjectMilestones milestones = (await Overview(_cast.Omar).GetOverviewAsync(_cast.ProjectId, Ct)).Milestones!;

        Assert.Equal((4, 1, late), (milestones.Progress.Count, milestones.Progress.ReachedCount, milestones.Progress.Next!.TaskId));
        Assert.Equal([(reached, true, false), (late, false, true), (next, false, false), (undated, false, false)],
            milestones.Listed.Select(milestone => (milestone.TaskId, milestone.IsReached, milestone.IsLate)));
        NewStatusUpdateForm week = new() { ProjectId = _cast.ProjectId, Value = StatusUpdateValue.OnTrack, Title = "Week", CurrentProgress = "Going.", NextSteps = "More." };
        long posted = await StatusUpdates(_cast.Mona).PostAsync(week, Ct);
        ProgressSnapshot snapshot = (await StatusUpdates(_cast.Mona).GetStatusUpdateAsync(posted, Ct)).Progress!;
        Assert.Equal((4, 1), (snapshot.MilestoneCount, snapshot.ReachedMilestoneCount));
    }

    [Fact]
    public async Task A_Rejected_Milestone_is_neither_counted_nor_listed_on_the_Overview_or_in_a_Status_update_snapshot()
    {
        await MarkAsync(_cast.Mona, _task);
        await _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_cast.Sami.Id] }] }, Ct);
        long deliverable = (await DetailAsync(_cast.Sami, _task)).Review!.Deliverables[0].Id;
        await _cast.Sami.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Reject, Comment = "Cut it" }, Ct);
        await Tasks(_cast.Mona).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Rejected }, Ct);

        ProjectMilestones milestones = (await Overview(_cast.Omar).GetOverviewAsync(_cast.ProjectId, Ct)).Milestones!;

        Assert.Equal((0, 0), (milestones.Progress.Count, milestones.Progress.ReachedCount));
        Assert.Empty(milestones.Listed);
        NewStatusUpdateForm week = new() { ProjectId = _cast.ProjectId, Value = StatusUpdateValue.OnTrack, Title = "Week", CurrentProgress = "Going.", NextSteps = "More." };
        long posted = await StatusUpdates(_cast.Mona).PostAsync(week, Ct);
        ProgressSnapshot snapshot = (await StatusUpdates(_cast.Mona).GetStatusUpdateAsync(posted, Ct)).Progress!;
        Assert.Equal((0, 0), (snapshot.MilestoneCount, snapshot.ReachedMilestoneCount));
    }

    [Fact]
    public async Task A_Backlog_s_Overview_shows_no_Milestones()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);

        Assert.Null((await Overview(_cast.Mona).GetOverviewAsync(backlog, Ct)).Milestones);
    }

    [Fact]
    public async Task The_Milestone_condition_finds_Milestones_and_their_dates_answer_Due_date_and_Late_but_never_Original_due_date_or_pushes()
    {
        long pushed = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Pushed task");
        await Tasks(_cast.Sami).AssignTaskAsync(new AssignTaskForm { TaskId = pushed, PersonId = _huda.Id, DueDate = TODAY.AddDays(-2) }, Ct);
        await Dates(_cast.Sami).ChangeDatesAsync(ChangeDatesForm.ForDueDate(pushed, TODAY.AddDays(-1)), Ct);
        await MarkAsync(_cast.Mona, _task);
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, TODAY.AddDays(-1)), Ct);
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, TODAY.AddDays(-3)), Ct);
        FilterDate yesterday = new() { Kind = RelativeDay.On, On = TODAY.AddDays(-1) };

        Assert.Equal([_task], await FindAsync(Flag(FilterField.Milestone)));
        Assert.Equal([pushed], await FindAsync(Flag(FilterField.Milestone, isNo: true)));
        Assert.Equal(Sorted(_task, pushed), await FindAsync(Flag(FilterField.Late)));
        Assert.Equal(Sorted(_task, pushed), await FindAsync(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.Before, Date = new FilterDate() }));
        Assert.Equal([pushed], await FindAsync(new FilterCondition { Field = FilterField.OriginalDueDate, Operator = FilterOperator.Before, Date = yesterday }));
        Assert.Equal([pushed], await FindAsync(new FilterCondition { Field = FilterField.PushCount, Operator = FilterOperator.AtLeast, Values = ["1"] }));
        Assert.Equal([pushed], await FindAsync(new FilterCondition { Field = FilterField.PushCount, Operator = FilterOperator.AtLeast, Values = ["0"] }));
        Assert.DoesNotContain(_task, await FindAsync(new FilterCondition { Field = FilterField.ShiftPushCount, Operator = FilterOperator.Is, Values = ["0"] }));
        Assert.DoesNotContain(_task, await FindAsync(new FilterCondition { Field = FilterField.OriginalDueDate, Operator = FilterOperator.IsEmpty }));
    }

    [Fact]
    public async Task A_shift_that_reaches_a_Milestone_moves_its_date_without_counting_a_push()
    {
        long blocking = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Finish the art");
        await Tasks(_cast.Sami).AssignTaskAsync(new AssignTaskForm { TaskId = blocking, PersonId = _huda.Id, DueDate = DUE }, Ct);
        await MarkAsync(_cast.Mona, _task);
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await _cast.Workspace.Server.Api<IDependencyService>(BrowserOf(_cast.Mona))
            .SetDependencyAsync(new DependencyForm { TaskId = _task, OtherTaskId = blocking, Direction = DependencyDirection.BlockedBy }, Ct);

        DateChangeResult moved = await Dates(_cast.Sami).ChangeDatesAsync(ChangeDatesForm.ForDueDate(blocking, DUE.AddDays(3)), Ct);

        Assert.Equal(_task, Assert.Single(moved.Shifted).TaskId);
        TaskDetail shifted = await DetailAsync(_cast.Mona, _task);
        Assert.True(shifted.DueDate > DUE);
        Assert.Equal((null, 0, 0), (shifted.OriginalDueDate, shifted.PushCount, shifted.ShiftPushCount));
        Assert.Contains(await ProjectActivityAsync(), entry => entry.Kind == ProjectActivityKind.MilestoneMoved && entry.ToDate == shifted.DueDate);
    }

    [Fact]
    public async Task A_notice_of_a_Milestone_that_left_its_project_since_tells_the_id_of_the_project_it_names()
    {
        await MarkAsync(_cast.Mona, _task);
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await CheckOnAsync(DUE.AddDays(1));
        Assert.Null(Assert.Single(await NoticesAsync(_cast.Mona)).TaskProjectId);
        long other = await _cast.Mona.CreateProjectAsync("Autumn release", _cast.ArtId);
        await HomeAsync(other);

        await _cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = _cast.ProjectId }, Ct);

        InboxItemView notice = Assert.Single(await NoticesAsync(_cast.Mona));
        Assert.Equal((_cast.ProjectId, other, "Autumn release"), (notice.ProjectId, notice.TaskProjectId, notice.TaskProject));
    }

    [Fact]
    public async Task The_Project_owner_is_told_once_when_a_Milestone_goes_late_and_its_assignee_sees_it_in_the_Today_strip()
    {
        await _cast.Mona.AssignAsync(_task, _huda.Id);
        await MarkAsync(_cast.Mona, _task);
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await CheckOnAsync(DUE);
        Assert.Equal(0, await ToldAsync(_cast.Mona));

        await CheckOnAsync(DUE.AddDays(1));
        await CheckOnAsync(DUE.AddDays(2));

        InboxItemView notice = Assert.Single(await NoticesAsync(_cast.Mona));
        Assert.Equal((_task, _cast.ProjectId), (notice.TaskId, notice.ProjectId));
        Assert.Contains("Ship the beta", notice.Text);
        foreach (TestWorkspace.Member untold in new[] { _cast.Sami, _cast.Dina, _cast.Lina, _huda })
            Assert.Equal(0, await ToldAsync(untold));

        TodayTask today = Assert.Single((await _cast.Workspace.Server.Api<IMyWorkService>(BrowserOf(_huda)).GetTodayAsync(Ct)).Tasks);
        Assert.Equal((_task, true, true), (today.TaskId, today.IsMilestone, today.IsLate));
        Assert.True((await DetailAsync(_huda, _task)).IsLate);
    }

    [Fact]
    public async Task With_no_Project_owner_the_owning_team_s_lead_and_Dispatchers_are_told_or_the_nearest_ancestor_lead()
    {
        await Projects(_cast.Mona).SetOwnerAsync(new ProjectOwnerForm { ProjectId = _cast.ProjectId, PersonId = null }, Ct);
        await MarkAsync(_cast.Mona, _task);
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await CheckOnAsync(DUE.AddDays(1));

        Assert.Equal((1, 1, 0, 0), (await ToldAsync(_cast.Sami), await ToldAsync(_cast.Dina), await ToldAsync(_cast.Lina), await ToldAsync(_cast.Mona)));

        await RemoveLeadsAsync();
        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED), Ct);
        await CheckOnAsync(MOVED.AddDays(1));

        Assert.Equal((1, 1, 1), (await ToldAsync(_cast.Sami), await ToldAsync(_cast.Dina), await ToldAsync(_cast.Lina)));
    }

    [Fact]
    public async Task A_moved_date_that_passes_too_is_told_again_and_a_date_set_already_passed_tells_at_once_all_but_whoever_set_it()
    {
        await MarkAsync(_cast.Mona, _task);
        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await CheckOnAsync(DUE.AddDays(1));
        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED), Ct);
        await CheckOnAsync(MOVED.AddDays(1));
        Assert.Equal(MOVED.AddDays(1), await ToldOnAsync(_cast.Mona));

        _cast.MoveTo(MOVED.AddDays(2));
        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED.AddDays(-1)), Ct);
        Assert.Equal(MOVED.AddDays(2), await ToldOnAsync(_cast.Mona));

        await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED.AddDays(-2)), Ct);
        await CheckOnAsync(MOVED.AddDays(3));
        Assert.Equal(MOVED.AddDays(2), await ToldOnAsync(_cast.Mona));
    }

    [Fact]
    public async Task What_told_of_a_late_Milestone_stops_being_new_once_its_date_moves_ahead()
    {
        await MarkAsync(_cast.Mona, _task);
        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await CheckOnAsync(DUE.AddDays(1));
        Assert.True(Assert.Single(await NoticesAsync(_cast.Mona)).IsNew);

        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED), Ct);

        Assert.False(Assert.Single(await NoticesAsync(_cast.Mona)).IsNew);
    }

    [Fact]
    public async Task What_told_of_a_late_Milestone_is_dealt_with_once_it_is_reached_moved_or_unmarked()
    {
        await MarkAsync(_cast.Mona, _task);
        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await CheckOnAsync(DUE.AddDays(1));
        Assert.False(await IsSettledAsync());

        await Tasks(_huda).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        Assert.True(await IsSettledAsync());
        await Tasks(_huda).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);
        Assert.False(await IsSettledAsync());

        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, MOVED), Ct);
        Assert.True(await IsSettledAsync());
        await CheckOnAsync(MOVED.AddDays(1));
        Assert.Equal((false, true), (await IsSettledAsync(), await IsNewAsync()));

        await UnmarkAsync(_cast.Mona, _task);
        Assert.Equal((true, false), (await IsSettledAsync(), await IsNewAsync()));

        async Task<bool> IsNewAsync() => Assert.Single(await NoticesAsync(_cast.Mona)).IsNew;
        async Task<bool> IsSettledAsync() => Assert.Single(await NoticesAsync(_cast.Mona)).Standing.IsSettled;
    }

    [Fact]
    public async Task A_reached_Milestone_is_not_told_of_and_reopening_it_past_its_date_tells_all_but_whoever_reopened_it()
    {
        await _cast.Mona.AssignAsync(_task, _huda.Id);
        await MarkAsync(_cast.Mona, _task);
        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await Tasks(_huda).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await CheckOnAsync(DUE.AddDays(1));
        Assert.Equal(0, await ToldAsync(_cast.Mona));

        await Tasks(_huda).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);
        Assert.Equal(1, await ToldAsync(_cast.Mona));
        Assert.Equal(0, await ToldAsync(_huda));

        await Tasks(_huda).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await Tasks(_cast.Mona).SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);
        Assert.Equal(1, await ToldAsync(_cast.Mona));
    }

    [Fact]
    public async Task Two_checks_at_once_tell_once()
    {
        await MarkAsync(_cast.Mona, _task);
        for (int race = 0; race < RACES; race++)
        {
            DateOnly date = DUE.AddDays(7 * race);
            await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, date), Ct);
            _cast.MoveTo(date.AddDays(1));

            await WhileHeldAsync(() => _cast.Workspace.Server.RunCheckAsync<LateMilestoneWorker>(), () => _cast.Workspace.Server.RunCheckAsync<LateMilestoneWorker>());

            Assert.Equal(date.AddDays(1), await ToldOnAsync(_cast.Mona));
        }
    }

    [Fact]
    public async Task The_check_and_a_move_of_the_date_at_once_leave_the_moved_date_to_be_told_of_when_it_passes()
    {
        await MarkAsync(_cast.Mona, _task);
        await Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        for (int race = 0; race < RACES; race++)
        {
            DateOnly passed = (await DetailAsync(_cast.Mona, _task)).DueDate!.Value;
            DateOnly moved = passed.AddDays(7);
            _cast.MoveTo(passed.AddDays(1));

            await WhileHeldAsync(() => _cast.Workspace.Server.RunCheckAsync<LateMilestoneWorker>(),
                () => Dates(_huda).ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, moved), Ct));

            await CheckOnAsync(moved.AddDays(1));
            Assert.Equal(moved.AddDays(1), await ToldOnAsync(_cast.Mona));
        }
    }

    [Fact]
    public async Task Agents_set_the_mark_with_create_task_and_update_task_and_read_it_with_get_task_list_tasks_and_get_project()
    {
        await using McpClient agent = await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(BrowserOf(_cast.Mona))).AccessToken);

        long created = (await agent.ReadAsync<CreatedItem>("create_task", new { task = new { projectId = _cast.ProjectId, name = "Open the doors", dueDate = "2027-03-25", isMilestone = true } })).Id;

        Assert.True((await agent.ReadAsync<AgentTask>("get_task", new { taskId = created })).IsMilestone);
        Assert.True((await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _cast.ProjectId } })).Items.Single(row => row.Id == created).IsMilestone);
        ProjectMilestones milestones = (await agent.ReadAsync<AgentProject>("get_project", new { projectId = _cast.ProjectId })).Milestones!;
        Assert.Equal((1, created, new DateOnly(2027, 3, 25)), (milestones.Progress.Count, milestones.Progress.Next!.TaskId, milestones.Progress.Next.Date!.Value));

        await agent.CallOkAsync("update_task", new { update = new { taskId = created, isMilestone = false } });

        TaskDetail unmarked = await DetailAsync(_cast.Mona, created);
        Assert.Equal((false, new DateOnly(2027, 3, 25)), (unmarked.IsMilestone, unmarked.OriginalDueDate!.Value));
    }

    private Task HomeAsync(long projectId, long? taskId = null) => _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = taskId ?? _task, ProjectId = projectId }, Ct);

    /// <summary>The project that owns the task with <paramref name="taskId" />, deleted or not, and whether it is a Milestone.</summary>
    private async Task<(long ProjectId, bool IsMilestone)> OwnerAsync(long taskId)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        TaskItem owned = await db.Tasks.IgnoreQueryFilters().SingleAsync(task => task.Id == taskId, Ct);
        return (owned.ProjectId, owned.IsMilestone);
    }

    private async Task<int> LandedAsync(TestWorkspace.Member member)
    {
        int landed = 0;
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            landed += (await _cast.Workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(queue, Ct)).Count(item => item.Kind == NoticeKind.LandedInIntake);

        return landed;
    }

    private IDeletionService Deletion(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IDeletionService>(BrowserOf(member));

    private static bool IsMilestoneEntry(ProjectActivityView entry) => entry.Kind is ProjectActivityKind.MilestoneMarked or ProjectActivityKind.MilestoneUnmarked;

    private static FilterCondition InIntake() => new() { Field = FilterField.Intake, Operator = FilterOperator.IsNot, HasNone = true };

    private static FilterCondition Flag(FilterField field, bool isNo = false) => new() { Field = field, Operator = FilterOperator.Is, IsNo = isNo };

    private static long[] Sorted(params long[] ids) => ids.Order().ToArray();

    private Task MarkAsync(TestWorkspace.Member member, long taskId) => Tasks(member).SetMilestoneAsync(new MilestoneForm { TaskId = taskId, IsMilestone = true }, Ct);

    private Task UnmarkAsync(TestWorkspace.Member member, long taskId) => Tasks(member).SetMilestoneAsync(new MilestoneForm { TaskId = taskId }, Ct);

    /// <summary>A Milestone Mona adds and dates with <paramref name="date" />.</summary>
    private async Task<long> MilestoneAsync(string name, DateOnly? date)
    {
        long milestone = await _cast.Mona.QuickAddAsync(_cast.ProjectId, name);
        await MarkAsync(_cast.Mona, milestone);
        if (date is not null)
            await Dates(_cast.Mona).ChangeDatesAsync(ChangeDatesForm.ForDueDate(milestone, date), Ct);

        return milestone;
    }

    private Task<TaskDetail> DetailAsync(TestWorkspace.Member member, long taskId) => Tasks(member).GetTaskAsync(taskId, Ct);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(TestWorkspace.Member reader, long taskId) =>
        _cast.Workspace.Server.Api<ITaskActivityService>(BrowserOf(reader)).GetActivityAsync(taskId, Ct);

    private Task<IReadOnlyList<ProjectActivityView>> ProjectActivityAsync() => Overview(_cast.Omar).GetActivityAsync(_cast.ProjectId, Ct);

    private async Task<long[]> FindAsync(FilterCondition condition) =>
        (await _cast.Workspace.Server.Api<ISearchService>(BrowserOf(_cast.Mona)).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct))
        .Tasks.Items.Select(task => task.Id).Order().ToArray();

    private async Task RemoveLeadsAsync()
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.TeamMemberships.Where(membership => membership.TeamId == _cast.ArtId && membership.Role != TeamRole.Member)
            .ExecuteUpdateAsync(set => set.SetProperty(membership => membership.Role, TeamRole.Member), Ct);
    }

    private async Task<IReadOnlyList<InboxItemView>> NoticesAsync(TestWorkspace.Member member)
    {
        List<InboxItemView> told = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            told.AddRange((await _cast.Workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(queue, Ct)).Where(item => item.Kind == NoticeKind.MilestoneLate));

        return told;
    }

    private async Task<int> ToldAsync(TestWorkspace.Member member) => (await NoticesAsync(member)).Count;

    /// <summary>The day the one item that tells <paramref name="member" /> of the late Milestone is from.</summary>
    private async Task<DateOnly> ToldOnAsync(TestWorkspace.Member member) => DateOnly.FromDateTime(Assert.Single(await NoticesAsync(member)).At.UtcDateTime);

    /// <summary>Moves the clock to <paramref name="day" /> and runs one check of the late Milestone job.</summary>
    private Task CheckOnAsync(DateOnly day)
    {
        _cast.MoveTo(day);
        return _cast.Workspace.Server.RunCheckAsync<LateMilestoneWorker>();
    }

    private Task WhileHeldAsync(params Func<Task>[] changes) => _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {_task} FOR NO KEY UPDATE", changes);

    /// <summary>A browser signed in as <paramref name="member" /> now, whose session the moved clock has not ended.</summary>
    private CookieContainer BrowserOf(TestWorkspace.Member member) => _cast.Workspace.Server.CreateSessionBrowser(member.Id);

    private ITaskService Tasks(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ITaskService>(BrowserOf(member));

    private ITaskDateService Dates(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ITaskDateService>(BrowserOf(member));

    private IProjectService Projects(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IProjectService>(BrowserOf(member));

    private IProjectOverviewService Overview(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IProjectOverviewService>(BrowserOf(member));

    private IStatusUpdateService StatusUpdates(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IStatusUpdateService>(BrowserOf(member));
}
