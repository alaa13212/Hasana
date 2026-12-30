using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class StatusUndoTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly START = new(2026, 12, 16);
    private static readonly DateOnly DUE = new(2026, 12, 22);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtAndEngineeringCast _cast = null!;
    private TestWorkspace.Member _sara = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers));
        _sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (_cast.ArtId, TeamRole.Member));
        _task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task Completing_offers_Undo_for_five_minutes_that_opens_the_task_and_erases_its_entry()
    {
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);
        IReadOnlyList<ActivityView> before = await ActivityAsync(_task);

        StatusChangeResult completed = await SetAsync(_cast.Mona, WorkStatus.Done);

        Assert.Equal((WorkStatus.Done, _cast.Workspace.Server.Clock.GetUtcNow().AddMinutes(5)), (completed.Status, completed.UndoExpiresAt));
        Assert.Equal(before.Count + 1, (await ActivityAsync(_task)).Count);

        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        Assert.Equal((WorkStatus.InProgress, null), await StateAsync(_task));
        Assert.Equal(before, await ActivityAsync(_task));
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => _cast.Mona.Undo.UndoAsync(completed.UndoToken.Value, Ct));
    }

    [Fact]
    public async Task Completing_counts_the_subtasks_at_any_depth_it_leaves_open()
    {
        long outline = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Outline" }, Ct);
        await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = outline, Name = "Thumbnails" }, Ct);
        long colours = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Colours" }, Ct);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = colours, Status = WorkStatus.Done }, Ct);

        Assert.Equal(2, (await SetAsync(_cast.Mona, WorkStatus.Done)).OpenSubtaskCount);
        Assert.Equal(0, (await SetAsync(_cast.Mona, WorkStatus.ToDo)).OpenSubtaskCount);
    }

    [Fact]
    public async Task Undoing_a_reopen_makes_the_task_Done_again_with_its_earlier_completion_time_and_tells_nobody()
    {
        long blocked = await BlockedBySketchAsync();
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        (WorkStatus Status, DateTimeOffset? ClosedAt) done = await StateAsync(_task);
        MyTaskRow back = Assert.Single((await MineAsync(_sara)).YourMove);
        int entries = (await ActivityAsync(_task)).Count;
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(3));

        StatusChangeResult reopened = await SetAsync(_cast.Mona, WorkStatus.ToDo);
        Assert.Equal((WorkStatus.ToDo, null), await StateAsync(_task));
        Assert.Equal([blocked], (await MineAsync(_sara)).WaitingOnOthers.Select(row => row.Task.Id));

        await _cast.Mona.Undo.UndoAsync(reopened.UndoToken!.Value, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal(done, await StateAsync(_task));
        Assert.Equal(entries, (await ActivityAsync(_task)).Count);
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
        MyTaskRow again = Assert.Single((await MineAsync(_sara)).YourMove);
        Assert.Equal((back.Task.Id, true), (again.Task.Id, again.IsBack));
    }

    [Fact]
    public async Task Undoing_a_reopen_into_the_Intake_puts_back_the_Start_date_it_dropped()
    {
        await _cast.Mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(DUE), Start = new DateUpdate(START) }, Ct);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            await db.Tasks.Where(task => task.Id == _task).ExecuteUpdateAsync(set => set.SetProperty(task => task.AssigneeId, (long?)null), Ct);

        int entries = (await ActivityAsync(_task)).Count;
        StatusChangeResult reopened = await SetAsync(_cast.Mona, WorkStatus.ToDo);
        Assert.Null((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).StartDate);

        await _cast.Mona.Undo.UndoAsync(reopened.UndoToken!.Value, Ct);

        TaskDetail undone = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((WorkStatus.Done, START, entries), (undone.Status, undone.StartDate, (await ActivityAsync(_task)).Count));
        await using HasanaDbContext after = _cast.Workspace.OpenDatabase();
        Assert.Null((await after.Tasks.SingleAsync(task => task.Id == _task, Ct)).IntakeEnteredAt);
    }

    [Fact]
    public async Task Undoing_a_decline_puts_the_task_back_in_the_Intake_with_its_waiting_time_question_review_and_decision_and_tells_nobody()
    {
        long request = await RequestedOfEngineeringAsync();
        IIntakeService intake = Intake(_cast.Lina);
        await _cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = request, Date = DUE }, Ct);
        await intake.AskRequesterAsync(new AskRequesterForm { TaskId = request, Question = "Which aspect ratio?" }, Ct);
        await _cast.Mona.RequestApprovalAsync(request, _sara);
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = request, Question = "Which style?", DeciderId = _sara.Id }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(6));
        Snapshot before = await SnapshotAsync(request);
        Assert.Equal((1, 1), (before.OpenRounds, before.OpenDecisions));
        TaskDetail shown = await _cast.Mona.Tasks.GetTaskAsync(request, Ct);
        int askedToReview = await _cast.Workspace.ToldAsync(_sara, NoticeKind.ReviewRequested);
        int askedToDecide = await _cast.Workspace.ToldAsync(_sara, NoticeKind.DecisionRequested);

        StatusChangeResult declined = await intake.DeclineAsync(new DeclineForm { TaskId = request, Reason = "Not this season", IsNoticeHeld = true }, Ct);
        Assert.Equal(WorkStatus.Rejected, declined.Status);
        Assert.Empty(Assert.Single(await intake.GetIntakeAsync(new IntakeQuery { TeamId = _cast.EngineeringId }, Ct)).Tasks);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.Declined));

        await _cast.Lina.Undo.UndoAsync(declined.UndoToken!.Value, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal(before, await SnapshotAsync(request));
        TaskDetail undone = await _cast.Mona.Tasks.GetTaskAsync(request, Ct);
        Assert.Equal(shown.DecisionRequests![0].Rounds[0].AnswerDue, undone.DecisionRequests![0].Rounds[0].AnswerDue);
        Assert.True(undone.DecisionRequests[0].IsWaiting);
        Assert.Equal(request, Assert.Single(Assert.Single(await intake.GetIntakeAsync(new IntakeQuery { TeamId = _cast.EngineeringId }, Ct)).Tasks).Id);
        Assert.Equal((0, askedToReview, askedToDecide),
            (await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.Declined), await _cast.Workspace.ToldAsync(_sara, NoticeKind.ReviewRequested), await _cast.Workspace.ToldAsync(_sara, NoticeKind.DecisionRequested)));
        Assert.True((await _sara.Tasks.GetTaskAsync(request, Ct)).Review!.Deliverables[0].CanAnswer);
    }

    [Fact]
    public async Task A_question_the_Requester_answered_after_the_decline_stays_answered()
    {
        long request = await RequestedOfEngineeringAsync();
        await Intake(_cast.Lina).AskRequesterAsync(new AskRequesterForm { TaskId = request, Question = "Which aspect ratio?" }, Ct);
        StatusChangeResult declined = await Intake(_cast.Lina).DeclineAsync(new DeclineForm { TaskId = request, Reason = "No answer", IsNoticeHeld = true }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await CommentAsync(_cast.Mona, new NewCommentForm { TaskId = request, Body = "Wide" });

        await _cast.Lina.Undo.UndoAsync(declined.UndoToken!.Value, Ct);

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Null((await db.Tasks.SingleAsync(task => task.Id == request, Ct)).QuestionAskedById);
    }

    [Fact]
    public async Task An_answer_given_while_the_decline_could_be_undone_is_told_once_to_whoever_asked_after_the_Undo()
    {
        long request = await RequestedOfEngineeringAsync();
        await Intake(_cast.Lina).AskRequesterAsync(new AskRequesterForm { TaskId = request, Question = "Which aspect ratio?" }, Ct);
        StatusChangeResult declined = await Intake(_cast.Lina).DeclineAsync(new DeclineForm { TaskId = request, Reason = "No answer", IsNoticeHeld = true }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await CommentAsync(_cast.Mona, new NewCommentForm { TaskId = request, Body = "Wide" });
        await CommentAsync(_cast.Mona, new NewCommentForm { TaskId = request, Body = "Or square" });
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Lina, NoticeKind.QuestionAnswered));

        await _cast.Lina.Undo.UndoAsync(declined.UndoToken!.Value, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await _cast.Workspace.ToldAsync(_cast.Lina, NoticeKind.QuestionAnswered));
    }

    [Fact]
    public async Task An_answer_given_while_the_completion_could_be_undone_is_told_once_and_brings_the_task_back_to_its_assignee()
    {
        long request = await QuestionedTaskOfOmarAsync();
        StatusChangeResult completed = await CompleteAsync(_cast.Omar, request);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await CommentAsync(_cast.Mona, new NewCommentForm { TaskId = request, Body = "Wide" });

        await _cast.Omar.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        Assert.True(Assert.Single((await MineAsync(_cast.Omar)).YourMove).IsBack);
        Assert.Equal((1, 1), (await _cast.Workspace.ToldAsync(_cast.Omar, NoticeKind.QuestionAnswered), await _cast.Workspace.ToldAsync(_cast.Lina, NoticeKind.QuestionAnswered)));
    }

    [Fact]
    public async Task A_question_the_Requester_answered_and_took_back_is_open_again_after_the_Undo()
    {
        long request = await QuestionedTaskOfOmarAsync();
        StatusChangeResult completed = await CompleteAsync(_cast.Omar, request);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _cast.Workspace.Server.Api<ICommentService>(_cast.Mona.Browser).DeleteCommentAsync(await CommentAsync(_cast.Mona, new NewCommentForm { TaskId = request, Body = "Wide" }), Ct);

        await _cast.Omar.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        Assert.Equal([request], (await MineAsync(_cast.Omar)).WaitingOnOthers.Select(row => row.Task.Id));
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Lina, NoticeKind.QuestionAnswered));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_question_ended_by_assigning_the_completed_task_to_its_Requester_stays_ended_after_the_Undo(bool isPassedOn)
    {
        long request = await QuestionedTaskOfOmarAsync();
        TestWorkspace.Member assignee = isPassedOn ? _cast.Omar : _cast.Mona;
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { PersonId = _cast.Mona.Id, TeamId = _cast.EngineeringId, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        StatusChangeResult completed = await CompleteAsync(_cast.Mona, request);
        await _cast.Lina.AssignAsync(request, _cast.Mona.Id);
        if (isPassedOn)
            await _cast.Lina.AssignAsync(request, _cast.Omar.Id);

        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        MyTasks mine = await MineAsync(assignee);
        Assert.Contains(request, mine.YourMove.Select(row => row.Task.Id));
        Assert.Empty(mine.WaitingOnOthers);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Lina, NoticeKind.QuestionAnswered));
    }

    [Fact]
    public async Task Undoing_a_completion_opens_the_withdrawn_decision_and_its_Due_date_pause_runs_on()
    {
        await _cast.Mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(DUE) }, Ct);
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which style?", DeciderId = _sara.Id }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(2));
        Snapshot before = await SnapshotAsync(_task);
        Assert.Equal((1, 1), (before.OpenDecisions, before.OpenPauses));

        StatusChangeResult completed = await SetAsync(_cast.Mona, WorkStatus.Done);
        Assert.False((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests![0].IsOpen);
        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        Assert.Equal(before, await SnapshotAsync(_task));
        DecisionRequestView asked = (await _sara.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests![0];
        await _sara.DecisionRequests.DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = asked.Id, Version = asked.Version, Outcome = Domain.Reviews.DecisionOutcome.Answered, Answer = "Flat" }, Ct);
        TaskDetail decided = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((DUE.AddDays(2), 0), (decided.DueDate, decided.PushCount));
    }

    [Fact]
    public async Task Held_notices_reach_assignees_of_blocked_tasks_once_when_the_offer_closes_or_expires_and_never_after_Undo()
    {
        long blocked = await BlockedBySketchAsync();
        long earlier = await _sara.QuickAddOwnAsync(_cast.ProjectId, "Ink the logo");
        IReadOnlyList<long> order = (await MineAsync(_sara)).YourMove.Select(row => row.Task.Id).ToList();
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        StatusChangeResult undone = await SetAsync(_cast.Mona, WorkStatus.Done);
        Assert.Equal([blocked, earlier], (await MineAsync(_sara)).YourMove.Select(row => row.Task.Id));
        await _cast.Mona.Undo.UndoAsync(undone.UndoToken!.Value, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();
        MyTasks waiting = await MineAsync(_sara);
        Assert.Equal(order, waiting.YourMove.Select(row => row.Task.Id));
        Assert.False(Assert.Single(waiting.WaitingOnOthers).IsBack);
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            Assert.False(await db.MyTaskPlaces.AnyAsync(place => place.TaskId == blocked, Ct));
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));

        StatusChangeResult closed = await SetAsync(_cast.Mona, WorkStatus.Done);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
        await Task.WhenAll(_cast.Mona.Undo.CloseAsync(closed.UndoToken!.Value, Ct), _cast.Mona.Undo.CloseAsync(closed.UndoToken.Value, Ct));
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));

        long request = await RequestedOfEngineeringAsync();
        StatusChangeResult declined = await Intake(_cast.Lina).DeclineAsync(new DeclineForm { TaskId = request, Reason = "Not now", IsNoticeHeld = true }, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.Declined));
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => _cast.Lina.Undo.UndoAsync(declined.UndoToken!.Value, Ct));
    }

    [Fact]
    public async Task A_held_completion_the_maker_reopens_tells_nobody_unless_the_reopen_is_undone()
    {
        await BlockedBySketchAsync();
        StatusChangeResult completed = await SetAsync(_cast.Mona, WorkStatus.Done);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
        StatusChangeResult reopened = await SetAsync(_cast.Mona, WorkStatus.ToDo);
        await _cast.Mona.Undo.CloseAsync(completed.UndoToken!.Value, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _cast.Mona.Undo.UndoAsync(completed.UndoToken.Value, Ct));
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
        await _cast.Mona.Undo.UndoAsync(reopened.UndoToken!.Value, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));

        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.ToDo }, Ct);
        await SetAsync(_cast.Mona, WorkStatus.Done);
        await SetAsync(_cast.Mona, WorkStatus.ToDo);
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
    }

    [Fact]
    public async Task Completing_or_declining_a_task_that_makes_a_next_copy_offers_no_Undo_and_tells_at_once()
    {
        await BlockedBySketchAsync();
        await _cast.Mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(DUE) }, Ct);
        await _cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = RepeatKind.WorkingDays }, Ct);

        StatusChangeResult completed = await SetAsync(_cast.Mona, WorkStatus.Done);

        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Empty(await db.StatusChanges.ToListAsync(Ct));
        long copy = await db.Tasks.Where(task => task.Repeat != null).Select(task => task.Id).SingleAsync(Ct);
        DateOnly due = (await _cast.Mona.Tasks.GetTaskAsync(copy, Ct)).DueDate!.Value;
        Assert.Equal((null, WorkStatus.Done), (completed.UndoToken, completed.Status));
        Assert.Equal(new NextCopy(due) { Path = ProjectLink.TaskPathOf(_cast.ProjectId, copy) }, completed.NextCopy);

        await _cast.Mona.AssignTeamAsync(copy, _cast.EngineeringId);
        Assert.Null((await Intake(_cast.Lina).DeclineAsync(new DeclineForm { TaskId = copy, Reason = "Not ours", IsNoticeHeld = true }, Ct)).UndoToken);
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.Declined));
    }

    [Fact]
    public async Task Closing_as_Rejected_after_a_review_offers_no_Undo_and_tells_at_once()
    {
        await BlockedBySketchAsync();
        await _cast.Mona.RequestApprovalAsync(_task, _sara);
        long deliverable = (await _sara.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables[0].Id;
        await _sara.Reviews.GiveVerdictAsync(new Application.Reviews.VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = 1, Verdict = Domain.Reviews.Verdict.Reject, Comment = "Start over" }, Ct);

        Assert.Equal(StatusChangeResult.NONE, await SetAsync(_cast.Mona, WorkStatus.Rejected));

        Assert.Equal(WorkStatus.Rejected, (await StateAsync(_task)).Status);
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Empty(await db.StatusChanges.ToListAsync(Ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undoing_a_merge_gives_the_duplicate_back_all_that_moved_to_the_original_and_tells_nobody(bool isOriginalDone)
    {
        long original = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Rig the hero, again");
        if (isOriginalDone)
            await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = original, Status = WorkStatus.Done }, Ct);

        long waiting = await BlockedBySketchAsync();
        long duplicate = await LinkedDuplicateAsync(waiting);
        (Snapshot, Snapshot, Snapshot, MergedLinks) before = await StandingAsync();

        StatusChangeResult merged = await MergeAsync(duplicate, original);
        Assert.Equal(WorkStatus.Rejected, (await StateAsync(duplicate)).Status);
        Assert.NotEqual(before.Item4, (await StandingAsync()).Item4);
        await _cast.Lina.Undo.UndoAsync(merged.UndoToken!.Value, Ct);

        Assert.Equal(before, await StandingAsync());
        Assert.Contains(duplicate, (await Intake(_cast.Lina).GetIntakeAsync(new IntakeQuery { TeamId = _cast.EngineeringId }, Ct))[0].Tasks.Select(row => row.Id));
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.MergedAsDuplicate));
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));

        async Task<(Snapshot, Snapshot, Snapshot, MergedLinks)> StandingAsync() =>
            (await SnapshotAsync(duplicate), await SnapshotAsync(original), await SnapshotAsync(waiting), await LinksAsync(duplicate, original));
    }

    [Fact]
    public async Task A_held_merge_tells_the_Requester_once_the_offer_closes_and_leaves_no_record_when_it_expires()
    {
        long duplicate = await RequestedOfEngineeringAsync();
        StatusChangeResult merged = await MergeAsync(duplicate, _task);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.MergedAsDuplicate));

        await _cast.Lina.Undo.CloseAsync(merged.UndoToken!.Value, Ct);

        Assert.Equal(1, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.MergedAsDuplicate));
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.MergedAsDuplicate));
    }

    [Fact]
    public async Task Undoing_a_merge_is_refused_when_a_dependency_it_would_give_back_makes_a_circle_now()
    {
        long waiting = await BlockedBySketchAsync();
        long duplicate = await LinkedDuplicateAsync(waiting);
        StatusChangeResult merged = await MergeAsync(duplicate, await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the hero, again"));
        await DependOnAsync(duplicate, waiting);

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _cast.Lina.Undo.UndoAsync(merged.UndoToken!.Value, Ct));

        Assert.Equal(WorkStatus.Rejected, (await StateAsync(duplicate)).Status);
    }

    [Fact]
    public async Task Undoing_a_reopen_is_refused_while_the_task_repeats()
    {
        await _cast.Mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(DUE) }, Ct);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        StatusChangeResult reopened = await SetAsync(_cast.Mona, WorkStatus.ToDo);
        await _cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = RepeatKind.WorkingDays }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _cast.Mona.Undo.UndoAsync(reopened.UndoToken!.Value, Ct));
        Assert.Equal((WorkStatus.ToDo, null), await StateAsync(_task));

        await _cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = null }, Ct);
        await _cast.Mona.Undo.UndoAsync(reopened.UndoToken!.Value, Ct);
        Assert.Equal(WorkStatus.Done, (await StateAsync(_task)).Status);
    }

    [Fact]
    public async Task Undo_is_refused_to_another_person_and_once_the_status_moved_but_not_for_other_edits()
    {
        StatusChangeResult first = await SetAsync(_cast.Mona, WorkStatus.Done);
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoNotYours, () => _sara.Undo.UndoAsync(first.UndoToken!.Value, Ct));
        await _sara.RenameAsync(_task, "Sketch the hero (revised)");
        await CommentAsync(_sara, new NewCommentForm { TaskId = _task, Body = "Looks good" });
        await _cast.Mona.AssignAsync(_task, _sara.Id);
        await _cast.Mona.Undo.UndoAsync(first.UndoToken!.Value, Ct);
        TaskDetail undone = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((WorkStatus.ToDo, "Sketch the hero (revised)", _sara.Id), (undone.Status, undone.Name, undone.Assignee!.Id));

        StatusChangeResult second = await SetAsync(_cast.Mona, WorkStatus.Done);
        await _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.ToDo }, Ct);
        await _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _cast.Mona.Undo.UndoAsync(second.UndoToken!.Value, Ct));

        StatusChangeResult third = await SetAsync(_cast.Mona, WorkStatus.ToDo);
        await _sara.Reviews.RequestApprovalAsync(new Application.Reviews.RequestApprovalForm { TaskId = _task, Deliverables = [new Application.Reviews.DeliverableForm { Name = "Sketch", ReviewerIds = [_cast.Mona.Id], IsOptional = true }, new Application.Reviews.DeliverableForm { Name = "Notes", ReviewerIds = [_cast.Mona.Id] }] }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _cast.Mona.Undo.UndoAsync(third.UndoToken!.Value, Ct));
    }

    [Fact]
    public async Task Undoing_a_decline_is_refused_once_the_task_was_given_to_someone_or_its_maker_no_longer_triages()
    {
        long request = await RequestedOfEngineeringAsync();
        StatusChangeResult declined = await Intake(_cast.Lina).DeclineAsync(new DeclineForm { TaskId = request, Reason = "Not now", IsNoticeHeld = true }, Ct);
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            await db.TeamMemberships.Where(seat => seat.PersonId == _cast.Lina.Id).ExecuteUpdateAsync(set => set.SetProperty(seat => seat.Role, TeamRole.Member), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.TriageNotAllowed, () => _cast.Lina.Undo.UndoAsync(declined.UndoToken!.Value, Ct));

        await _cast.Omar.AssignAsync(request, _cast.Omar.Id);
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            await db.TeamMemberships.Where(seat => seat.PersonId == _cast.Lina.Id).ExecuteUpdateAsync(set => set.SetProperty(seat => seat.Role, TeamRole.Lead), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _cast.Lina.Undo.UndoAsync(declined.UndoToken!.Value, Ct));
    }

    [Fact]
    public async Task A_Milestone_loses_and_keeps_its_reached_entry_with_the_Undo_and_its_late_notice_is_held()
    {
        await MakeLateMilestoneOfSaraAsync();
        int reached = await ReachedAsync();

        StatusChangeResult reopened = await SetAsync(_cast.Mona, WorkStatus.ToDo);
        await _cast.Mona.Undo.UndoAsync(reopened.UndoToken!.Value, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal((reached, 0), (await ReachedAsync(), await _cast.Workspace.ToldAsync(_sara, NoticeKind.MilestoneLate)));

        await SetAsync(_cast.Mona, WorkStatus.ToDo);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_sara, NoticeKind.MilestoneLate));
        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.MilestoneLate));

        StatusChangeResult completed = await SetAsync(_cast.Mona, WorkStatus.Done);
        Assert.Equal(reached + 1, await ReachedAsync());
        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        Assert.Equal((reached, 1), (await ReachedAsync(), await _cast.Workspace.ToldAsync(_sara, NoticeKind.MilestoneLate)));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo)]
    [InlineData(WorkStatus.InProgress)]
    public async Task A_late_Milestone_reopened_twice_within_the_offer_tells_its_owner_once(WorkStatus last)
    {
        await MakeLateMilestoneOfSaraAsync();
        await SetAsync(_cast.Mona, WorkStatus.ToDo);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await SetAsync(_cast.Mona, WorkStatus.Done);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await SetAsync(_cast.Mona, last);

        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.MilestoneLate));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_late_Milestone_reopened_tells_its_owner_once_when_work_starts_or_its_next_completion_is_undone(bool isCompletedAgain)
    {
        await MakeLateMilestoneOfSaraAsync();
        await SetAsync(_cast.Mona, WorkStatus.ToDo);
        if (isCompletedAgain)
            await _cast.Mona.Undo.UndoAsync((await SetAsync(_cast.Mona, WorkStatus.Done)).UndoToken!.Value, Ct);
        else
            await SetAsync(_cast.Mona, WorkStatus.InProgress);

        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.MilestoneLate));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo, WorkStatus.InProgress)]
    [InlineData(WorkStatus.InProgress, WorkStatus.ToDo)]
    public async Task Undoing_a_start_or_a_stop_puts_the_status_back_and_erases_its_entry(WorkStatus from, WorkStatus to)
    {
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = from }, Ct);
        IReadOnlyList<ActivityView> before = await ActivityAsync(_task);

        StatusChangeResult changed = await SetAsync(_cast.Mona, to);
        Assert.Equal((from, to), (changed.StatusBefore, changed.Status));
        await _cast.Mona.Undo.UndoAsync(changed.UndoToken!.Value, Ct);

        Assert.Equal((from, null), await StateAsync(_task));
        Assert.Equal(before, await ActivityAsync(_task));
    }

    [Fact]
    public async Task Undoing_a_start_leaves_a_question_asked_meanwhile_unanswered()
    {
        long task = await QuestionedTaskOfOmarAsync();
        StatusChangeResult started = await _cast.Omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress, IsNoticeHeld = true }, Ct);
        QuestionAsker asker = await AskerAsync(task);

        await _cast.Omar.Undo.UndoAsync(started.UndoToken!.Value, Ct);

        Assert.Equal((WorkStatus.ToDo, null), await StateAsync(task));
        Assert.Equal(asker, await AskerAsync(task));
    }

    [Fact]
    public async Task A_start_cannot_be_undone_once_the_task_is_completed()
    {
        StatusChangeResult started = await SetAsync(_cast.Mona, WorkStatus.InProgress);
        await SetAsync(_cast.Mona, WorkStatus.Done);

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoChangedSince, () => _cast.Mona.Undo.UndoAsync(started.UndoToken!.Value, Ct));

        Assert.Equal(WorkStatus.Done, (await StateAsync(_task)).Item1);
    }

    [Fact]
    public async Task A_status_the_task_has_already_and_an_agents_completion_offer_no_Undo_and_tell_at_once()
    {
        await BlockedBySketchAsync();
        Assert.Equal(StatusChangeResult.NONE, await SetAsync(_cast.Mona, WorkStatus.ToDo));

        await using McpClient agent = await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Mona.Browser)).AccessToken);
        await agent.CallOkAsync("set_completed", new { taskId = _task, isCompleted = true });

        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Empty(await db.StatusChanges.ToListAsync(Ct));
    }

    [Fact]
    public async Task Two_Undos_at_once_put_the_task_back_once()
    {
        StatusChangeResult completed = await SetAsync(_cast.Mona, WorkStatus.Done);
        Refusal?[] outcomes = [null, null];
        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {_task} FOR NO KEY UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct)),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct)));

        Assert.Equal([null, Refusal.UndoExpired], outcomes.Order());
        Assert.Equal((WorkStatus.ToDo, null), await StateAsync(_task));
    }

    [Fact]
    public async Task Undoing_a_completion_publishes_live_updates_to_watchers_of_the_task_its_project_and_the_blocked_task()
    {
        long blocked = await BlockedBySketchAsync();
        StatusChangeResult completed = await SetAsync(_cast.Mona, WorkStatus.Done);
        ChangeSignal[] signals = [new(), new(), new(), new()];
        LiveItem[] items = [new(LiveItemKind.Task, _task), new(LiveItemKind.Project, _cast.ProjectId), new(LiveItemKind.Task, blocked), new(LiveItemKind.MyWork, _sara.Id)];
        List<IAsyncDisposable> watches = [];
        foreach ((int index, LiveItem item) in items.Index())
            watches.Add(await _cast.Workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(item, signals[index].SignalAsync));

        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        await Task.WhenAll(signals.Select(signal => signal.WaitAsync()));
        foreach (IAsyncDisposable watch in watches)
            await watch.DisposeAsync();
    }

    private Task<StatusChangeResult> SetAsync(TestWorkspace.Member member, WorkStatus status) =>
        member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = status, IsNoticeHeld = true }, Ct);

    private static Task<StatusChangeResult> CompleteAsync(TestWorkspace.Member member, long taskId) =>
        member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);

    /// <summary>Makes the sketch, completed, a Milestone past its date in a project Sara owns.</summary>
    private async Task MakeLateMilestoneOfSaraAsync()
    {
        await _cast.Mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(new DateOnly(2026, 12, 7)) }, Ct);
        await _cast.Mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = _cast.ProjectId, PersonId = _sara.Id }, Ct);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = _task, IsMilestone = true }, Ct);
    }

    /// <summary>A task Mona asked Engineering for, given to Omar, with Lina's question to Mona unanswered.</summary>
    private async Task<long> QuestionedTaskOfOmarAsync()
    {
        long request = await RequestedOfEngineeringAsync();
        await Intake(_cast.Lina).AskRequesterAsync(new AskRequesterForm { TaskId = request, Question = "Which aspect ratio?" }, Ct);
        await _cast.Lina.AcceptAsync(request, _cast.Omar.Id);
        return request;
    }

    /// <summary>A request Mona likes, related to the sketch, that the task with <paramref name="waitingId" /> waits on.</summary>
    private async Task<long> LinkedDuplicateAsync(long waitingId)
    {
        long duplicate = await RequestedOfEngineeringAsync();
        await DependOnAsync(waitingId, duplicate);
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        db.RelatedTasks.AddRange(new RelatedTask { TaskId = duplicate, RelatedId = _task }, new RelatedTask { TaskId = _task, RelatedId = duplicate });
        db.TaskLikes.Add(new TaskLike { TaskId = duplicate, PersonId = _cast.Mona.Id });
        await db.SaveChangesAsync(Ct);
        return duplicate;
    }

    private Task DependOnAsync(long blockedId, long blockingId) =>
        _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blockedId, OtherTaskId = blockingId, Direction = DependencyDirection.BlockedBy }, Ct);

    private Task<StatusChangeResult> MergeAsync(long duplicateId, long originalId) =>
        Intake(_cast.Lina).MergeAsync(new MergeDuplicateForm { TaskId = duplicateId, OriginalId = originalId, IsNoticeHeld = true }, Ct);

    /// <summary>The links and Likes of the two tasks, as text.</summary>
    private async Task<MergedLinks> LinksAsync(long duplicateId, long originalId)
    {
        long[] ids = [duplicateId, originalId];
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        List<Dependency> dependencies = await db.Dependencies.Where(link => ids.Contains(link.BlockingTaskId) || ids.Contains(link.BlockedTaskId)).OrderBy(link => link.BlockingTaskId).ThenBy(link => link.BlockedTaskId).ToListAsync(Ct);
        List<RelatedTask> related = await db.RelatedTasks.Where(link => ids.Contains(link.TaskId)).OrderBy(link => link.TaskId).ThenBy(link => link.RelatedId).ToListAsync(Ct);
        List<TaskLike> likes = await db.TaskLikes.Where(like => ids.Contains(like.TaskId)).OrderBy(like => like.TaskId).ThenBy(like => like.PersonId).ToListAsync(Ct);
        return new MergedLinks(string.Join(' ', dependencies.Select(link => $"{link.BlockingTaskId}>{link.BlockedTaskId}")), string.Join(' ', related.Select(link => $"{link.TaskId}-{link.RelatedId}")),
            string.Join(' ', likes.Select(like => $"{like.TaskId}+{like.PersonId}")));
    }

    /// <summary>A task of Sara that waits on the sketch.</summary>
    private async Task<long> BlockedBySketchAsync()
    {
        long blocked = await _sara.QuickAddOwnAsync(_cast.ProjectId, "Ink the hero");
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = _task, Direction = DependencyDirection.BlockedBy }, Ct);
        return blocked;
    }

    /// <summary>A task Mona asked Engineering for, waiting in its Intake.</summary>
    private async Task<long> RequestedOfEngineeringAsync()
    {
        long request = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the hero");
        await _cast.Mona.AssignTeamAsync(request, _cast.EngineeringId);
        return request;
    }

    private IIntakeService Intake(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IIntakeService>(member.Browser);

    private Task<long> CommentAsync(TestWorkspace.Member member, NewCommentForm comment) =>
        _cast.Workspace.Server.Api<ICommentService>(member.Browser).AddCommentAsync(comment, Ct);

    private Task<MyTasks> MineAsync(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IMyWorkService>(member.Browser).GetMyTasksAsync(new MyTasksQuery(), Ct);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(long taskId) => _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(taskId, Ct);

    private async Task<int> ReachedAsync()
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        return await db.ProjectActivities.CountAsync(entry => entry.Kind == ProjectActivityKind.MilestoneReached && entry.MilestoneId == _task, Ct);
    }

    private async Task<QuestionAsker> AskerAsync(long taskId)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        return (await db.Tasks.SingleAsync(item => item.Id == taskId, Ct)).QuestionAsker;
    }

    private async Task<(WorkStatus Status, DateTimeOffset? ClosedAt)> StateAsync(long taskId)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.Id == taskId, Ct);
        return (task.Status, task.ClosedAt);
    }

    /// <summary>Everything a status change closes on a task, as it is stored.</summary>
    private async Task<Snapshot> SnapshotAsync(long taskId)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.Id == taskId, Ct);
        return new Snapshot(task.Status, task.ClosedAt, task.IntakeEnteredAt, task.QuestionAskedById, task.IsWithReviewers, task.PendingTypeName,
            await db.Deliverables.CountAsync(deliverable => deliverable.Review.TaskId == taskId && deliverable.IsAwaited && deliverable.Rounds.All(round => round.EndedAt == null), Ct),
            await db.DecisionRequests.CountAsync(decision => decision.TaskId == taskId && decision.Rounds.All(round => round.EndedAt == null), Ct),
            await db.DueDatePauses.CountAsync(pause => pause.TaskId == taskId && pause.ResumedAt == null, Ct),
            await db.TaskActivities.CountAsync(entry => entry.TaskId == taskId, Ct));
    }

    // ReSharper disable NotAccessedPositionalProperty.Local -- two snapshots are compared whole.
    /// <summary>What two tasks are linked to and who likes them.</summary>
    private sealed record MergedLinks(string Dependencies, string Related, string Likes);

    private sealed record Snapshot(WorkStatus Status, DateTimeOffset? ClosedAt, DateTimeOffset? IntakeEnteredAt, long? QuestionAskedById, bool IsWithReviewers, string? PendingTypeName,
        int OpenRounds, int OpenDecisions, int OpenPauses, int Entries);
}
