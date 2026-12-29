using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class AssignmentUndoTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly START = new(2026, 12, 16);
    private static readonly DateOnly REQUESTED = new(2026, 12, 18);
    private static readonly DateOnly DUE = new(2026, 12, 22);
    private static readonly DateOnly LATER = new(2026, 12, 24);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _tariq = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        (Team art, Team engineering, Person mona, Person lina, Person omar, Person tariq) = await _workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            Team engineeringTeam = seed.Team("Engineering");
            return (
                artTeam,
                engineeringTeam,
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Lina Haddad", (engineeringTeam, TeamRole.Lead)),
                seed.Person("Omar Salem", (engineeringTeam, TeamRole.Member)),
                seed.Person("Tariq Nassar", (artTeam, TeamRole.Member)));
        });
        _art = art.Id;
        _engineering = engineering.Id;
        _mona = _workspace.MemberFor(mona);
        _lina = _workspace.MemberFor(lina);
        _omar = _workspace.MemberFor(omar);
        _tariq = _workspace.MemberFor(tariq);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Direct_assignment_offers_Undo_that_restores_assignee_followers_and_erases_activity()
    {
        await _mona.Followers.FollowTaskAsync(_task, Ct);
        int entriesBefore = (await ActivityAsync(_mona, _task)).Count;

        AssignmentChangeResult assigned = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, IsNoticeHeld = true }, Ct);

        Assert.NotNull(assigned.UndoToken);
        Assert.Equal(_workspace.Server.Clock.GetUtcNow().AddMinutes(5), assigned.UndoExpiresAt);
        Assert.Equal("Tariq Nassar", assigned.AssigneeName);
        Assert.False(assigned.IsInIntake);
        Assert.Equal(0, await _workspace.ToldAsync(_tariq, NoticeKind.Assigned));

        await _mona.Undo.UndoAsync(assigned.UndoToken!.Value, Ct);
        await _workspace.ExpireDateChangesAsync();

        TaskDetail undone = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Null(undone.Assignee);
        Assert.Null(undone.AssigneeTeam);
        Assert.Contains(undone.Followers, follower => follower.Id == _mona.Id);
        Assert.DoesNotContain(undone.Followers, follower => follower.Id == _tariq.Id);
        Assert.Equal(entriesBefore, (await ActivityAsync(_mona, _task)).Count);
        Assert.Equal(0, await _workspace.ToldAsync(_tariq, NoticeKind.Assigned));
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => _mona.Undo.UndoAsync(assigned.UndoToken.Value, Ct));
    }

    [Fact]
    public async Task Accepting_from_Intake_with_dates_and_shifted_dependent_undoes_everything_including_Intake_waiting_time()
    {
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = REQUESTED }, Ct);
        await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id }, Ct);
        long blocked = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignTeamAsync(blocked, _engineering);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = blocked, PersonId = _omar.Id, DueDate = REQUESTED.AddDays(1) }, Ct);
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = _task, Direction = DependencyDirection.BlockedBy }, Ct);

        DateTimeOffset intakeEnteredAt;
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            intakeEnteredAt = (await db.Tasks.SingleAsync(item => item.Id == _task, Ct)).IntakeEnteredAt!.Value;

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(6));
        int taskEntriesBefore = (await ActivityAsync(_lina, _task)).Count;
        int blockedEntriesBefore = (await ActivityAsync(_mona, blocked)).Count;
        int assignedBefore = await _workspace.ToldAsync(_omar, NoticeKind.Assigned);
        int dueBefore = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);

        AssignmentChangeResult accepted = await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, DueDate = DUE, IsNoticeHeld = true }, Ct);

        Assert.NotNull(accepted.UndoToken);
        Assert.Equal(accepted.UndoToken, accepted.Dates!.UndoToken);
        Assert.Single(accepted.Dates.Shifted);
        Assert.Equal(assignedBefore, await _workspace.ToldAsync(_omar, NoticeKind.Assigned));
        Assert.Equal(dueBefore, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));

        await _lina.Undo.UndoAsync(accepted.UndoToken.Value, Ct);
        await _workspace.ExpireDateChangesAsync();

        TaskDetail undone = await _lina.Tasks.GetTaskAsync(_task, Ct);
        TaskDetail undoneBlocked = await _mona.Tasks.GetTaskAsync(blocked, Ct);
        Assert.Null(undone.Assignee);
        Assert.Equal(_engineering, undone.AssigneeTeam!.Id);
        Assert.Equal(_omar.Id, undone.SuggestedAssignee!.Id);
        Assert.Null(undone.DueDate);
        Assert.Null(undone.OriginalDueDate);
        Assert.Equal(REQUESTED.AddDays(1), undoneBlocked.DueDate);
        Assert.Equal(0, undoneBlocked.ShiftPushCount);
        Assert.Equal(taskEntriesBefore, (await ActivityAsync(_lina, _task)).Count);
        Assert.Equal(blockedEntriesBefore, (await ActivityAsync(_mona, blocked)).Count);
        Assert.Equal(assignedBefore, await _workspace.ToldAsync(_omar, NoticeKind.Assigned));
        Assert.Equal(dueBefore, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            Assert.Equal(intakeEnteredAt, (await db.Tasks.SingleAsync(item => item.Id == _task, Ct)).IntakeEnteredAt);
    }

    [Fact]
    public async Task Accepting_from_Intake_sets_a_Start_date_beside_the_Due_date_and_undoing_it_takes_both_back()
    {
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(_task, _engineering);

        AssignmentChangeResult accepted = await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, StartDate = START, DueDate = DUE, IsNoticeHeld = true }, Ct);

        TaskDetail planned = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((START, DUE), (planned.StartDate, planned.DueDate));
        Assert.Equal((null, START), (accepted.Dates!.Start.From, accepted.Dates.Start.To));
        await _lina.Undo.UndoAsync(accepted.UndoToken!.Value, Ct);
        TaskDetail undone = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, null, null), (undone.Assignee, undone.StartDate, undone.DueDate));
    }

    [Fact]
    public async Task Accepting_from_Intake_with_a_Start_date_after_the_Due_date_changes_nothing()
    {
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(_task, _engineering);

        await TestWorkspace.AssertRefusedAsync(Refusal.StartDateAfterDueDate,
            () => _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, StartDate = REQUESTED.AddDays(1) }, Ct));
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, StartDate = REQUESTED }, Ct);

        TaskDetail planned = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((REQUESTED, REQUESTED), (planned.StartDate, planned.DueDate));
    }

    [Fact]
    public async Task Someone_who_may_assign_but_not_change_the_dates_sets_no_Start_date_with_an_assignment()
    {
        await _mona.AssignAsync(_task, _mona.Id);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await _mona.AssignAsync(_task, _tariq.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, StartDate = START }, Ct));
    }

    [Fact]
    public async Task Assigning_as_a_hand_off_restores_request_chain_requester_dropped_start_date_and_holds_Intake_notice()
    {
        await _mona.AssignAsync(_task, _mona.Id);
        await _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(DUE), Start = new DateUpdate(START) }, Ct);
        int entriesBefore = (await ActivityAsync(_mona, _task)).Count;

        AssignmentChangeResult sent = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, TeamId = _engineering, IsNoticeHeld = true }, Ct);

        Assert.NotNull(sent.UndoToken);
        Assert.True(sent.IsInIntake);
        Assert.Equal("Engineering", sent.TeamName);
        Assert.Equal(0, await _workspace.ToldAsync(_lina, NoticeKind.LandedInIntake));
        TaskDetail after = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Null(after.StartDate);
        Assert.Equal(_mona.Id, after.Requester!.Id);
        Assert.NotNull(after.RequestChain);

        await _mona.Undo.UndoAsync(sent.UndoToken.Value, Ct);
        await _workspace.ExpireDateChangesAsync();

        TaskDetail undone = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(_mona.Id, undone.Assignee!.Id);
        Assert.Equal(_art, undone.AssigneeTeam!.Id);
        Assert.Null(undone.Requester);
        Assert.Null(undone.RequestChain);
        Assert.Equal(START, undone.StartDate);
        Assert.Equal(entriesBefore, (await ActivityAsync(_mona, _task)).Count);
        Assert.Equal(0, await _workspace.ToldAsync(_lina, NoticeKind.LandedInIntake));
    }

    [Fact]
    public async Task Held_assignment_notices_go_out_once_on_close_and_when_expired()
    {
        AssignmentChangeResult first = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, IsNoticeHeld = true }, Ct);
        Assert.Equal(0, await _workspace.ToldAsync(_tariq, NoticeKind.Assigned));

        await Task.WhenAll(_mona.Undo.CloseAsync(first.UndoToken!.Value, Ct), _mona.Undo.CloseAsync(first.UndoToken.Value, Ct));
        await _workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await _workspace.ToldAsync(_tariq, NoticeKind.Assigned));

        long secondTask = await _mona.QuickAddAsync(_project, "Colour the hero");
        AssignmentChangeResult second = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = secondTask, TeamId = _engineering, IsNoticeHeld = true }, Ct);
        Assert.Equal(0, await _workspace.ToldAsync(_lina, NoticeKind.LandedInIntake));

        await _workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await _workspace.ToldAsync(_lina, NoticeKind.LandedInIntake));
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => _mona.Undo.UndoAsync(second.UndoToken!.Value, Ct));
    }

    [Fact]
    public async Task Undo_is_refused_to_another_person_or_when_assignment_changed_since_but_unrelated_edits_do_not_block_it()
    {
        AssignmentChangeResult assigned = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, IsNoticeHeld = true }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoNotYours, () => _tariq.Undo.UndoAsync(assigned.UndoToken!.Value, Ct));

        await _tariq.RenameAsync(_task, "Sketch the hero (revised)");
        await _workspace.Server.Api<ICommentService>(_tariq.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "On it" }, Ct);

        await _mona.Undo.UndoAsync(assigned.UndoToken!.Value, Ct);
        Assert.Null((await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee);

        AssignmentChangeResult second = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, IsNoticeHeld = true }, Ct);
        await _tariq.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _mona.Id }, Ct);
        await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _mona.Undo.UndoAsync(second.UndoToken!.Value, Ct));
    }

    [Fact]
    public async Task Assigning_a_task_with_an_unanswered_question_to_its_Requester_restores_the_question_on_Undo()
    {
        await _mona.AssignTeamAsync(_task, _art);
        await _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser).SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _tariq.Id, Role = TeamRole.Lead }, Ct);
        await _workspace.Server.Api<IIntakeService>(_tariq.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = _task, Question = "Which aspect ratio?" }, Ct);

        AssignmentChangeResult accepted = await _tariq.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _mona.Id, IsNoticeHeld = true }, Ct);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            Assert.Null((await db.Tasks.SingleAsync(item => item.Id == _task, Ct)).QuestionAskedById);

        await _tariq.Undo.UndoAsync(accepted.UndoToken!.Value, Ct);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            Assert.Equal(_tariq.Id, (await db.Tasks.SingleAsync(item => item.Id == _task, Ct)).QuestionAskedById);
    }

    [Fact]
    public async Task An_agent_assignment_notifies_at_once_and_offers_no_Undo()
    {
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser)).AccessToken);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, assigneeId = _tariq.Id } });

        Assert.Equal(1, await _workspace.ToldAsync(_tariq, NoticeKind.Assigned));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Empty(await db.AssignmentChanges.ToListAsync(Ct));
    }

    [Fact]
    public async Task UndoDateChangeAsync_refuses_an_assignment_token_and_leaves_the_assignment_in_place()
    {
        AssignmentChangeResult assigned = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, IsNoticeHeld = true }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DateUndoExpired, () => _mona.Dates.UndoDateChangeAsync(assigned.UndoToken!.Value, Ct));
        Assert.Equal(_tariq.Id, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Id);

        long intakeTask = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignTeamAsync(intakeTask, _engineering);
        AssignmentChangeResult accepted = await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = intakeTask, PersonId = _omar.Id, DueDate = DUE, IsNoticeHeld = true }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DateUndoExpired, () => _lina.Dates.UndoDateChangeAsync(accepted.UndoToken!.Value, Ct));
        TaskDetail stillAccepted = await _lina.Tasks.GetTaskAsync(intakeTask, Ct);
        Assert.Equal((_omar.Id, DUE), (stillAccepted.Assignee!.Id, stillAccepted.DueDate));

        await _lina.Undo.UndoAsync(accepted.UndoToken!.Value, Ct);
        TaskDetail undone = await _lina.Tasks.GetTaskAsync(intakeTask, Ct);
        Assert.Equal((null, null), (undone.Assignee?.Id, undone.DueDate));
    }

    [Fact]
    public async Task Undoing_an_assignment_publishes_live_updates_to_watchers()
    {
        AssignmentChangeResult assigned = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, IsNoticeHeld = true }, Ct);
        ChangeSignal taskSignal = new();
        ChangeSignal projectSignal = new();
        ChangeSignal myWorkSignal = new();
        await using IAsyncDisposable watchTask = await _workspace.Server.ChangeFeed(_tariq.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), taskSignal.SignalAsync);
        await using IAsyncDisposable watchProject = await _workspace.Server.ChangeFeed(_tariq.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), projectSignal.SignalAsync);
        await using IAsyncDisposable watchMyWork = await _workspace.Server.ChangeFeed(_tariq.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _tariq.Id), myWorkSignal.SignalAsync);

        await _mona.Undo.UndoAsync(assigned.UndoToken!.Value, Ct);

        await Task.WhenAll(taskSignal.WaitAsync(), projectSignal.WaitAsync(), myWorkSignal.WaitAsync());
    }

    [Fact]
    public async Task Reassigning_with_a_later_Due_date_counts_a_push_and_holds_its_notice_until_the_offer_closes_or_is_undone()
    {
        await AcceptAsync(_task, DUE);
        int told = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);

        AssignmentChangeResult pushed = await ReassignAsync(LATER);

        TaskDetail later = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((LATER, DUE, 1), (later.DueDate, later.OriginalDueDate, later.PushCount));
        Assert.Equal((new DateMove(DUE, LATER), pushed.UndoToken), (pushed.Dates!.Due, pushed.Dates.UndoToken));
        Assert.Equal(told, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));

        await _lina.Undo.UndoAsync(pushed.UndoToken!.Value, Ct);
        TaskDetail undone = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((DUE, DUE, 0), (undone.DueDate, undone.OriginalDueDate, undone.PushCount));
        Assert.Equal(told, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));

        AssignmentChangeResult kept = await ReassignAsync(LATER);
        await _lina.Undo.CloseAsync(kept.UndoToken!.Value, Ct);
        Assert.Equal(told + 1, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));
    }

    [Fact]
    public async Task Reassigning_with_an_earlier_Due_date_counts_no_push_moves_no_dependent_and_tells_the_new_assignee_of_the_conflict()
    {
        long blocking = await _mona.QuickAddAsync(_project, "Pick the hero");
        long dependent = await _mona.QuickAddAsync(_project, "Ink the hero");
        foreach (long task in new[] { blocking, _task, dependent })
            await AcceptAsync(task, DUE);

        await WaitOnAsync(_task, blocking);
        await WaitOnAsync(dependent, _task);
        DateOnly? dependentDue = (await _lina.Tasks.GetTaskAsync(dependent, Ct)).DueDate;
        DateOnly earlier = DUE.AddDays(-1);

        AssignmentChangeResult moved = await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, DueDate = earlier }, Ct);

        TaskDetail detail = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((earlier, 0), (detail.DueDate, detail.PushCount));
        Assert.Empty(moved.Dates!.Shifted);
        Assert.Equal(dependentDue, (await _lina.Tasks.GetTaskAsync(dependent, Ct)).DueDate);
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task Accepting_from_Intake_with_a_Due_date_earlier_than_a_blocking_task_allows_tells_the_new_assignee_only_of_the_task()
    {
        long blocking = await _mona.QuickAddAsync(_project, "Pick the hero");
        await AcceptAsync(blocking, DUE);
        await AcceptAsync(_task, DUE);
        await WaitOnAsync(_task, blocking);
        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.LeftInConflict));

        await _workspace.Server.Api<IInboxService>(_omar.Browser).MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);
        await _lina.AssignTeamAsync(_task, _engineering);
        Assert.True((await _lina.Tasks.GetTaskAsync(_task, Ct)).Triage.CanTriage);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, DueDate = DUE.AddDays(-1) }, Ct);

        Assert.Equal(3, await _workspace.ToldAsync(_omar, NoticeKind.Assigned));
        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task Assigning_a_Milestone_with_a_date_moves_its_plain_date_on_the_projects_record_until_undone()
    {
        await _mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = _task, IsMilestone = true }, Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);

        AssignmentChangeResult moved = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _tariq.Id, DueDate = LATER, IsNoticeHeld = true }, Ct);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((LATER, null, 0), (detail.DueDate, detail.OriginalDueDate, detail.PushCount));
        Assert.True(moved.Dates!.IsMilestone);
        Assert.Equal(2, (await ActivityAsync(_mona, _task)).Count(entry => entry.Kind == ActivityKind.MilestoneDateChanged));
        Assert.Equal([LATER, DUE], await MilestoneMovesAsync());

        await _mona.Undo.UndoAsync(moved.UndoToken!.Value, Ct);

        Assert.Equal(DUE, (await _mona.Tasks.GetTaskAsync(_task, Ct)).DueDate);
        Assert.Equal([DUE], await MilestoneMovesAsync());
    }

    [Fact]
    public async Task Reassigning_a_paused_task_with_a_Due_date_notes_the_move_on_its_pause_until_undone()
    {
        await AcceptAsync(_task, DUE);
        await _workspace.PauseAsync(_task);

        AssignmentChangeResult moved = await ReassignAsync(LATER);
        Assert.Equal(_workspace.Server.Clock.GetUtcNow(), await PauseMovedAtAsync());

        await _lina.Undo.UndoAsync(moved.UndoToken!.Value, Ct);
        Assert.Null(await PauseMovedAtAsync());
    }

    [Fact]
    public async Task An_agent_accepting_from_Intake_moves_the_dates_and_dependents_telling_at_once_with_no_Undo_for_the_task()
    {
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(_task, _engineering);
        long dependent = await _mona.QuickAddAsync(_project, "Ink the hero");
        await AcceptAsync(dependent, REQUESTED);
        await WaitOnAsync(dependent, _task);
        await _workspace.PauseAsync(_task);
        await _workspace.ExpireDateChangesAsync();
        int assigned = await _workspace.ToldAsync(_omar, NoticeKind.Assigned);
        int moved = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_lina.Browser)).AccessToken);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, assigneeId = _omar.Id, dueDate = REQUESTED } });

        TaskDetail accepted = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((REQUESTED, REQUESTED, 0), (accepted.DueDate, accepted.OriginalDueDate, accepted.PushCount));
        Assert.Single(await ActivityAsync(_lina, _task), entry => entry.Kind == ActivityKind.DueDateChanged);
        Assert.Equal(1, (await _lina.Tasks.GetTaskAsync(dependent, Ct)).ShiftPushCount);
        Assert.Equal(_workspace.Server.Clock.GetUtcNow(), await PauseMovedAtAsync());
        Assert.Equal(assigned + 1, await _workspace.ToldAsync(_omar, NoticeKind.Assigned));
        Assert.Equal(moved + 1, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Empty(await db.AssignmentChanges.ToListAsync(Ct));
        Assert.Equal([dependent], await db.DateChanges.Select(change => change.TaskId).ToListAsync(Ct));
    }

    /// <summary>Asks Engineering for the task and has Lina give it to Omar with the Due date.</summary>
    private async Task AcceptAsync(long taskId, DateOnly due)
    {
        await _mona.AssignTeamAsync(taskId, _engineering);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = _omar.Id, DueDate = due }, Ct);
    }

    /// <summary>Lina takes the task herself with the Due date, holding its notices.</summary>
    private Task<AssignmentChangeResult> ReassignAsync(DateOnly due) =>
        _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _lina.Id, DueDate = due, IsNoticeHeld = true }, Ct);

    private Task WaitOnAsync(long blocked, long blocking) =>
        _workspace.Server.Api<IDependencyService>(_lina.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking, Direction = DependencyDirection.BlockedBy }, Ct);

    /// <summary>When the open pause of the task was last moved by hand.</summary>
    private async Task<DateTimeOffset?> PauseMovedAtAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return (await db.DueDatePauses.SingleAsync(pause => pause.TaskId == _task, Ct)).DueDateChangedAt;
    }

    /// <summary>The dates the project's activity says a Milestone moved to, the latest first.</summary>
    private async Task<IEnumerable<DateOnly?>> MilestoneMovesAsync() =>
        (await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct))
        .Where(entry => entry.Kind == ProjectActivityKind.MilestoneMoved).Select(entry => entry.ToDate);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(TestWorkspace.Member member, long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(taskId, Ct);
}
