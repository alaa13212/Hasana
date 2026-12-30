using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ActivityKind = Hasana.Domain.Activity.ActivityKind;

namespace Hasana.Server.Apis.Tests;

public sealed class VerdictChangeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtReviewersCast _cast = null!;
    private long _task;

    public async ValueTask InitializeAsync() => (_cast, _task) = await ArtReviewersCast.StartWithTaskAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Theory]
    [InlineData(Verdict.Approve, WorkStatus.Approved, Verdict.RequestChanges, WorkStatus.ChangesRequested)]
    [InlineData(Verdict.Approve, WorkStatus.Approved, Verdict.Reject, WorkStatus.ReviewRejected)]
    [InlineData(Verdict.Approve, WorkStatus.Approved, Verdict.Comment, WorkStatus.InReview)]
    [InlineData(Verdict.RequestChanges, WorkStatus.ChangesRequested, Verdict.Approve, WorkStatus.Approved)]
    [InlineData(Verdict.RequestChanges, WorkStatus.ChangesRequested, Verdict.Comment, WorkStatus.InReview)]
    [InlineData(Verdict.Reject, WorkStatus.ReviewRejected, Verdict.RequestChanges, WorkStatus.ChangesRequested)]
    [InlineData(Verdict.Reject, WorkStatus.ReviewRejected, Verdict.Comment, WorkStatus.InReview)]
    public async Task A_changed_verdict_takes_the_place_of_the_first_and_the_history_keeps_both(Verdict first, WorkStatus status, Verdict second, WorkStatus changed)
    {
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, first);
        Assert.Equal((status, true), ((await DetailAsync()).Status, (await OnlyAsync(_cast.Sara)).CanChangeVerdict));
        Assert.False((await OnlyAsync(_cast.Huda)).CanChangeVerdict);

        await ChangeAsync(_cast.Sara, second);

        TaskDetail detail = await DetailAsync();
        DeliverableView seen = await OnlyAsync(_cast.Sara);
        bool isTakenBack = second == Verdict.Comment;
        Assert.Equal((changed, changed.IsClosed()), (detail.Status, detail.Status.IsClosed()));
        Assert.Equal((isTakenBack, !isTakenBack, isTakenBack), (seen.CanAnswer, seen.CanChangeVerdict, seen.IsPending));
        Assert.Equal(isTakenBack ? null : second, Assert.Single(seen.Reviewers).Standing);
        Assert.Equal([(first, true, false), (second, false, true)], seen.Rounds[0].Verdicts.Select(verdict => (verdict.Verdict, verdict.IsReplaced, verdict.IsChange)));
    }

    [Fact]
    public async Task A_verdict_taken_back_is_given_anew_and_may_change_more_than_once()
    {
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.Reject);
        await ChangeAsync(_cast.Sara, Verdict.Comment);
        await TestWorkspace.AssertRefusedAsync(Refusal.NoVerdictToChange, () => ChangeAsync(_cast.Sara, Verdict.Approve));

        await GiveAsync(_cast.Sara, Verdict.Approve);
        await TestWorkspace.AssertRefusedAsync(Refusal.SameVerdict, () => ChangeAsync(_cast.Sara, Verdict.Approve));
        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);
        await ChangeAsync(_cast.Sara, Verdict.Approve);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Another_round_makes_it_too_late_to_change_a_verdict()
    {
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        long deliverable = (await OnlyAsync(_cast.Mona)).Id;
        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = deliverable }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictChangeAfterNewRound, () => _cast.Sara.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Approve, IsChange = true }, Ct));

        Assert.Equal((false, true), ((await OnlyAsync(_cast.Sara)).CanChangeVerdict, (await OnlyAsync(_cast.Sara)).CanAnswer));
    }

    [Theory]
    [InlineData(Verdict.Reject, WorkStatus.InProgress)]
    [InlineData(Verdict.Reject, WorkStatus.Rejected)]
    [InlineData(Verdict.Approve, WorkStatus.Done)]
    public async Task A_status_set_by_hand_makes_it_too_late_to_change_a_verdict_until_an_offered_Undo(Verdict first, WorkStatus byHand)
    {
        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, first);
        StatusChangeResult set = await StatusAsync(byHand);

        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictChangeAfterStatusSet, () => ChangeAsync(_cast.Sara, Verdict.RequestChanges));
        Assert.False((await OnlyAsync(_cast.Sara)).CanChangeVerdict);

        Assert.Equal(byHand == WorkStatus.Done, set.UndoToken is not null);
        if (set.UndoToken is not { } token)
            return;

        await _cast.Mona.Undo.UndoAsync(token, Ct);
        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task An_approval_that_made_the_next_copy_of_a_repeating_task_cannot_be_changed()
    {
        await DueOnAsync(10);
        await _cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = RepeatKind.WorkingDays }, Ct);
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.Approve);

        await TestWorkspace.AssertRefusedAsync(Refusal.VerdictChangeAfterNextCopy, () => ChangeAsync(_cast.Sara, Verdict.Comment));

        Assert.False((await OnlyAsync(_cast.Sara)).CanChangeVerdict);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_comment_on_the_task_and_a_verdict_of_another_reviewer_leave_a_verdict_open_to_change()
    {
        await RequestAsync(_cast.Sara, _cast.Huda);
        await GiveAsync(_cast.Sara, Verdict.Approve);
        await _cast.Workspace.Server.Api<ICommentService>(_cast.Mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Thank you" }, Ct);
        await GiveAsync(_cast.Huda, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);

        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);

        DeliverableView seen = await OnlyAsync(_cast.Huda);
        Assert.Equal((WorkStatus.ChangesRequested, true, 1), ((await DetailAsync()).Status, seen.CanChangeVerdict, seen.Approvals));
    }

    [Fact]
    public async Task A_cancelled_request_and_a_person_who_gave_none_change_no_verdict()
    {
        await RequestAsync(_cast.Sara, _cast.Huda);
        await TestWorkspace.AssertRefusedAsync(Refusal.NoVerdictToChange, () => ChangeAsync(_cast.Sara, Verdict.Approve));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotAReviewer, () => ChangeAsync(_cast.Mona, Verdict.Approve));
        await GiveAsync(_cast.Sara, Verdict.Approve);
        await _cast.Mona.Reviews.CancelRequestAsync(_task, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewRoundOver, () => ChangeAsync(_cast.Sara, Verdict.RequestChanges));
    }

    [Fact]
    public async Task Everyone_told_of_the_first_verdict_is_told_once_of_the_change()
    {
        await AskedByHudaAsync();
        await RequestAsync(_cast.Sara);
        await SendAsync(_cast.Sara, new Said(Verdict.Reject) { Comment = $"Off brief, [Lina](hasana:person/{_cast.Lina.Id})" });
        Assert.Contains(await ItemsAsync(_cast.Huda), item => item.Kind == NoticeKind.WorkRejected);

        await ChangeAsync(_cast.Sara, Verdict.Approve);

        foreach (TestWorkspace.Member told in new[] { _cast.Mona, _cast.Huda, _cast.Lina })
            Assert.Equal("⁨Sara Nasser⁩ changed their verdict and approved ⁨Sketch the hero⁩", Assert.Single(await ItemsAsync(told), item => item.Kind == NoticeKind.ReviewApproved).Text);

        Assert.DoesNotContain(await ItemsAsync(_cast.Sara), item => item.Kind == NoticeKind.ReviewApproved);
    }

    [Fact]
    public async Task Whoever_was_assigned_at_the_first_verdict_is_told_of_the_change_beside_the_assignee_now()
    {
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        await _cast.Lina.AssignAsync(_task, _cast.Huda.Id);

        await ChangeAsync(_cast.Sara, Verdict.Approve);

        foreach (TestWorkspace.Member told in new[] { _cast.Mona, _cast.Huda })
            Assert.Single(await ItemsAsync(told), item => item.Kind == NoticeKind.ReviewApproved);
    }

    [Fact]
    public async Task Everyone_told_of_the_first_verdict_is_told_of_every_later_change()
    {
        await AskedByHudaAsync();
        await RequestAsync(_cast.Sara);
        await SendAsync(_cast.Sara, new Said(Verdict.Reject) { Comment = $"Off brief, [Lina](hasana:person/{_cast.Lina.Id})" });
        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);

        await ChangeAsync(_cast.Sara, Verdict.Approve);

        foreach (TestWorkspace.Member told in new[] { _cast.Mona, _cast.Huda, _cast.Lina })
            Assert.Equal((1, 1), ((await ItemsAsync(told)).Count(item => item.Kind == NoticeKind.ReviewChangesRequested), (await ItemsAsync(told)).Count(item => item.Kind == NoticeKind.ReviewApproved)));
    }

    [Fact]
    public async Task A_person_told_of_the_first_verdict_who_may_no_longer_read_the_task_is_not_told_of_the_change()
    {
        TestWorkspace.Member omar = await _cast.Workspace.AddPersonAsync("Omar Said");
        await RequestAsync(_cast.Sara);
        await SendAsync(_cast.Sara, new Said(Verdict.RequestChanges) { Comment = $"Darker, [Omar](hasana:person/{omar.Id})" });
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal(1, await db.InboxItems.CountAsync(item => item.RecipientId == omar.Id, Ct));
        await db.TaskFollowers.Where(follower => follower.PersonId == omar.Id).ExecuteDeleteAsync(Ct);
        await db.Projects.Where(project => project.Id == _cast.ProjectId).ExecuteUpdateAsync(setters => setters.SetProperty(project => project.Visibility, ItemVisibility.Private), Ct);

        await ChangeAsync(_cast.Sara, Verdict.Approve);

        Assert.Equal(1, await db.InboxItems.CountAsync(item => item.RecipientId == omar.Id, Ct));
        Assert.Single(await ItemsAsync(_cast.Mona), item => item.Kind == NoticeKind.ReviewApproved);
    }

    [Fact]
    public async Task The_Requester_told_of_the_completion_is_told_of_the_change_that_opens_the_task()
    {
        await AskedByHudaAsync();
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.Approve);
        Assert.Single(await ItemsAsync(_cast.Huda), item => item.Kind == NoticeKind.TaskCompleted);

        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);

        Assert.Single(await ItemsAsync(_cast.Huda), item => item.Kind == NoticeKind.ReviewChangesRequested);
    }

    [Fact]
    public async Task The_Requester_is_told_once_when_a_verdict_changes_to_Reject()
    {
        await AskedByHudaAsync();
        await RequestAsync(_cast.Sara);
        await SendAsync(_cast.Sara, new Said(Verdict.RequestChanges) { Comment = $"Darker, [Huda](hasana:person/{_cast.Huda.Id})" });

        await ChangeAsync(_cast.Sara, Verdict.Reject);

        IReadOnlyList<InboxItemView> told = await ItemsAsync(_cast.Huda);
        Assert.Contains(told, item => item.Kind == NoticeKind.WorkRejected);
        Assert.DoesNotContain(told, item => item.Kind == NoticeKind.ReviewRejected);
    }

    [Fact]
    public async Task An_approval_changed_to_Request_changes_opens_the_task_and_moves_its_dates_for_the_whole_wait()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(13);
        await GiveAsync(_cast.Sara, Verdict.Approve);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);
        GoTo(14);

        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);

        TaskDetail detail = await DetailAsync();
        Assert.Null(detail.Pause);
        Assert.Equal((Day(16), Day(16), 0), (detail.DueDate, detail.OriginalDueDate, detail.PushCount));
    }

    [Fact]
    public async Task A_verdict_taken_back_pauses_the_Due_date_again_from_where_it_first_did()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(13);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(15), (await DetailAsync()).DueDate);

        await ChangeAsync(_cast.Sara, Verdict.Comment);
        TaskDetail waiting = await DetailAsync();
        Assert.Equal((Day(10), 3), (waiting.DueDate, waiting.Pause!.WaitedDays));

        GoTo(14);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(16), (await DetailAsync()).DueDate);
        Assert.Equal([(ActivityKind.DueDateExtended, "2026-12-10", "2026-12-15"), (ActivityKind.DueDatePutBack, "2026-12-15", "2026-12-10"), (ActivityKind.DueDateExtended, "2026-12-10", "2026-12-16")],
            (await FeedAsync()).Where(entry => entry.Kind is ActivityKind.DueDateExtended or ActivityKind.DueDatePutBack).OrderBy(entry => entry.Id).Select(entry => (entry.Kind, entry.From, entry.To)));
    }

    [Fact]
    public async Task A_Due_date_changed_by_hand_since_the_verdict_stays_through_every_change_to_another()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(13);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        await DueOnAsync(21);

        await ChangeAsync(_cast.Sara, Verdict.Reject);
        Assert.Equal(Day(21), (await DetailAsync()).DueDate);

        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(21), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_Due_date_changed_by_hand_since_the_verdict_moves_only_for_the_wait_after_it_is_taken_back()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(13);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        await DueOnAsync(21);

        await ChangeAsync(_cast.Sara, Verdict.Comment);
        TaskDetail waiting = await DetailAsync();
        Assert.Equal((Day(21), true), (waiting.DueDate, waiting.Pause is not null));

        GoTo(14);
        await GiveAsync(_cast.Sara, Verdict.Reject);
        Assert.Equal(Day(22), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_quick_verdict_changed_or_taken_back_the_same_day_moves_the_Due_date_one_working_day_in_all()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);

        await ChangeAsync(_cast.Sara, Verdict.Reject);
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);

        await ChangeAsync(_cast.Sara, Verdict.Comment);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_verdict_taken_back_and_given_again_the_same_day_adds_nothing_to_a_Due_date_changed_by_hand_between()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        await DueOnAsync(21);

        await ChangeAsync(_cast.Sara, Verdict.Comment);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);

        Assert.Equal(Day(21), (await DetailAsync()).DueDate);
    }

    [Theory]
    [InlineData(Verdict.Approve, Verdict.Comment, 10, true)]
    [InlineData(Verdict.Approve, Verdict.Approve, 10, false)]
    [InlineData(Verdict.Approve, Verdict.Reject, 16, false)]
    [InlineData(Verdict.RequestChanges, Verdict.Comment, 15, false)]
    [InlineData(Verdict.RequestChanges, Verdict.Approve, 15, false)]
    public async Task The_dates_follow_a_change_only_when_no_other_reviewer_sent_the_work_back(Verdict other, Verdict second, int due, bool isPaused)
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara, _cast.Huda);
        GoTo(13);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);
        GoTo(14);
        await GiveAsync(_cast.Huda, other);
        Assert.Equal(Day(15), (await DetailAsync()).DueDate);

        await ChangeAsync(_cast.Sara, second);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((Day(due), isPaused), (detail.DueDate, detail.Pause is not null));
    }

    [Theory]
    [InlineData(Verdict.RequestChanges, WorkStatus.ChangesRequested)]
    [InlineData(Verdict.Comment, WorkStatus.AwaitingDecision)]
    public async Task A_change_that_opens_the_task_brings_back_the_Decision_requests_its_closing_withdrew(Verdict second, WorkStatus status)
    {
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which font?", DeciderId = _cast.Huda.Id }, Ct);
        await _cast.Mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = Assert.Single((await DetailAsync()).DecisionRequests!).Id }, Ct);
        GoTo(9);
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which style?", DeciderId = _cast.Huda.Id }, Ct);
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.Approve);
        TaskDetail closed = await DetailAsync();
        Assert.Equal(WorkStatus.Approved, closed.Status);
        Assert.DoesNotContain(closed.DecisionRequests!, request => request.IsOpen);
        GoTo(10);

        await ChangeAsync(_cast.Sara, second);

        Assert.Equal(status, (await DetailAsync()).Status);
        DecisionRequestView back = Assert.Single((await _cast.Huda.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!, request => request.IsWaiting);
        Assert.Equal(("Which style?", true), (back.Rounds[0].Question, back.CanAnswer));
    }

    [Fact]
    public async Task A_verdict_that_changes_nothing_of_the_status_leaves_the_dates()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara, _cast.Huda);
        await GiveAsync(_cast.Sara, Verdict.Approve);
        await GiveAsync(_cast.Huda, Verdict.RequestChanges);
        DateOnly? due = (await DetailAsync()).DueDate;

        await ChangeAsync(_cast.Sara, Verdict.RequestChanges);

        Assert.Equal((due, WorkStatus.ChangesRequested), ((await DetailAsync()).DueDate, (await DetailAsync()).Status));
    }

    [Fact]
    public async Task An_earlier_approval_that_still_counts_does_not_stand_in_for_a_verdict_taken_back()
    {
        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = true, ShouldCountStaleApprovals = true }, Ct);
        await RequestAsync(_cast.Sara, _cast.Huda);
        await GiveAsync(_cast.Sara, Verdict.Approve);
        await GiveAsync(_cast.Huda, Verdict.RequestChanges);
        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = (await OnlyAsync(_cast.Mona)).Id }, Ct);
        await GiveAsync(_cast.Sara, Verdict.RequestChanges);

        await ChangeAsync(_cast.Sara, Verdict.Comment);

        DeliverableView seen = await OnlyAsync(_cast.Sara);
        Assert.Equal((0, true), (seen.Approvals, seen.CanAnswer));
        Assert.Contains(seen.WaitingOn, person => person.Id == _cast.Sara.Id);
    }

    [Fact]
    public async Task An_optional_deliverables_verdict_changes_without_moving_the_task()
    {
        await _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Huda.Id] }, new DeliverableForm { Name = "Video", IsOptional = true, ReviewerIds = [_cast.Sara.Id] }],
        }, Ct);
        await SendAsync(_cast.Sara, new Said(Verdict.Approve) { Name = "Video" });

        await SendAsync(_cast.Sara, new Said(Verdict.Reject) { Name = "Video", IsChange = true });

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, ReviewOutcome.Rejected), (detail.Status, detail.Review!.Deliverables.Single(part => part.Name == "Video").Outcome));
    }

    [Fact]
    public async Task A_status_set_by_hand_and_a_change_made_together_never_both_stand()
    {
        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        await RequestAsync(_cast.Sara);
        await GiveAsync(_cast.Sara, Verdict.Approve);
        VerdictForm change = FormOf(await OnlyAsync(_cast.Sara), new Said(Verdict.RequestChanges) { IsChange = true });

        Refusal?[] answers = await Task.WhenAll(
            RefusalOfAsync(() => StatusAsync(WorkStatus.Done)),
            RefusalOfAsync(() => _cast.Sara.Reviews.GiveVerdictAsync(change, Ct)));

        WorkStatus status = (await DetailAsync()).Status;
        Assert.Contains((answers[0], answers[1], status), new (Refusal?, Refusal?, WorkStatus)[]
        {
            (null, Refusal.VerdictChangeAfterStatusSet, WorkStatus.Done),
            (Refusal.ReviewOrDecisionOpen, null, WorkStatus.ChangesRequested),
        });
    }

    /// <summary>Makes the task one that Huda asked the team for, assigned to Mona.</summary>
    private async Task AskedByHudaAsync()
    {
        _task = await _cast.Huda.QuickAddAsync(await _cast.Huda.CreateProjectAsync("Asks", _cast.ArtId), "Sketch the hero");
        await _cast.Huda.AssignTeamAsync(_task, _cast.ArtId);
        await _cast.Lina.AcceptAsync(_task, _cast.Mona.Id);
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private static async Task<Refusal?> RefusalOfAsync(Func<Task> act)
    {
        try
        {
            await act();
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    private VerdictForm FormOf(DeliverableView deliverable, Said said) => new()
    {
        TaskId = _task,
        DeliverableId = deliverable.Id,
        Round = deliverable.Rounds.Count,
        Revision = deliverable.Rounds[^1].Revision,
        Verdict = said.Verdict,
        Comment = said.Comment,
        IsChange = said.IsChange,
    };

    private void GoTo(int day) => _cast.Workspace.Server.Clock.Advance(HasanaServer.START.AddDays(day - HasanaServer.START.Day) - _cast.Workspace.Server.Clock.GetUtcNow());

    private Task<TaskDetail> DetailAsync() => _cast.Mona.Tasks.GetTaskAsync(_task, Ct);

    private async Task<DeliverableView> OnlyAsync(TestWorkspace.Member reader, string name = "") => (await reader.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables.Single(deliverable => deliverable.Name == name);

    private Task<IReadOnlyList<ActivityView>> FeedAsync() => _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_task, Ct);

    private Task<StatusChangeResult> StatusAsync(WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = status }, Ct);

    private Task DueOnAsync(int day) => _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, Day(day)), Ct);

    private Task RequestAsync(params TestWorkspace.Member[] reviewers) => _cast.Mona.Reviews.RequestApprovalAsync(
        new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }] }, Ct);

    private Task GiveAsync(TestWorkspace.Member reviewer, Verdict verdict) => SendAsync(reviewer, new Said(verdict));

    private Task ChangeAsync(TestWorkspace.Member reviewer, Verdict verdict) => SendAsync(reviewer, new Said(verdict) { IsChange = true });

    private async Task SendAsync(TestWorkspace.Member reviewer, Said said) => await reviewer.Reviews.GiveVerdictAsync(FormOf(await OnlyAsync(reviewer, said.Name), said), Ct);

    /// <summary>Everything in the Inbox of <paramref name="member" /> about the task.</summary>
    private async Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member)
    {
        List<InboxItemView> items = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            items.AddRange((await _cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct)).Where(item => item.TaskId == _task));

        return items;
    }

    /// <summary>What a reviewer answers on the deliverable with <see cref="Name" />.</summary>
    private readonly record struct Said(Verdict Verdict)
    {
        public string Name { get; init; } = string.Empty;

        public string Comment { get; init; } = Verdict == Verdict.Approve ? string.Empty : "Redo the sky";

        public bool IsChange { get; init; }
    }
}
