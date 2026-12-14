using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Tests;

public sealed class ReviewedTaskTests
{
    private const long AUTHOR = 1;
    private const long SARA = 2;
    private const long OMAR = 3;
    private const long STRANGER = 9;

    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Requesting_a_Work_review_moves_the_task_In_review_and_records_the_status_change()
    {
        TaskItem task = NewTask(WorkStatus.InProgress);
        WorkReview review = NewWorkReview(SARA);
        ReviewedTask reviewed = new(task, new TaskReviewState(null, [], true));

        ReviewTransition transition = reviewed.RequestWork(review, NOW);

        Assert.Equal((WorkStatus.InProgress, WorkStatus.InReview), (transition.PreviousStatus, transition.Status));
        Assert.Equal(WorkStatus.InReview, task.Status);
        Assert.Equal([new ActivityChange(ActivityKind.StatusChanged, nameof(WorkStatus.InProgress), nameof(WorkStatus.InReview))], transition.Activity);
        Assert.Empty(transition.WithdrawnDecisions);
    }

    [Fact]
    public void Approving_the_Work_review_closes_the_task_and_withdraws_non_required_open_decisions()
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(SARA);
        DecisionRequest optionalDecision = NewDecision(OMAR, isRequired: false);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [optionalDecision], true));

        ReviewTransition transition = reviewed.GiveVerdict(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        Assert.Equal((WorkStatus.InReview, WorkStatus.Approved), (transition.PreviousStatus, transition.Status));
        Assert.True(task.IsClosed);
        Assert.False(optionalDecision.IsOpen);
        Assert.Equal([optionalDecision], transition.WithdrawnDecisions);
        Assert.Equal([
            new ActivityChange(ActivityKind.StatusChanged, nameof(WorkStatus.InReview), nameof(WorkStatus.Approved)),
            new ActivityChange(ActivityKind.DecisionWithdrawn, To: optionalDecision.CurrentRound.Question),
        ], transition.Activity);
    }

    [Fact]
    public void Asking_a_Decision_request_keeps_a_sent_back_status_but_moves_a_hand_set_status_to_Awaiting_decision()
    {
        TaskItem sentBackTask = NewTask(WorkStatus.ChangesRequested);
        DecisionRequest first = new() { TaskId = 1 };
        ReviewedTask sentBackReviewed = new(sentBackTask, new TaskReviewState(null, [], true));

        ReviewTransition kept = sentBackReviewed.AskDecision(first, new DecisionAsking(DecisionTermsOf(OMAR), new DecisionStart(AUTHOR, NOW), false));

        Assert.Equal((WorkStatus.ChangesRequested, WorkStatus.ChangesRequested), (kept.PreviousStatus, kept.Status));
        Assert.Empty(kept.Activity);

        TaskItem handSetTask = NewTask(WorkStatus.ToDo);
        DecisionRequest second = new() { TaskId = 1 };
        ReviewedTask handSetReviewed = new(handSetTask, new TaskReviewState(null, [], true));

        ReviewTransition moved = handSetReviewed.AskDecision(second, new DecisionAsking(DecisionTermsOf(OMAR), new DecisionStart(AUTHOR, NOW), false));

        Assert.Equal((WorkStatus.ToDo, WorkStatus.AwaitingDecision), (moved.PreviousStatus, moved.Status));
        Assert.Equal(WorkStatus.AwaitingDecision, handSetTask.Status);
    }

    [Fact]
    public void Deciding_the_last_Decision_request_restores_the_Work_reviews_sent_back_status_when_the_task_was_awaiting_decision()
    {
        TaskItem task = NewTask(WorkStatus.AwaitingDecision);
        WorkReview review = NewWorkReview(SARA);
        review.Answer(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.RequestChanges, At = NOW });
        DecisionRequest decision = NewDecision(OMAR, isRequired: true);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [decision], true));

        ReviewTransition transition = reviewed.Decide(decision, new DecisionTaking(new DecisionAttempt(OMAR, DecisionOutcome.Answered, null, decision.Version, "Yes"), NOW));

        Assert.Equal((WorkStatus.AwaitingDecision, WorkStatus.ChangesRequested), (transition.PreviousStatus, transition.Status));
        Assert.Equal(WorkStatus.ChangesRequested, task.Status);
    }

    [Fact]
    public void Setting_a_closed_status_by_hand_ends_the_Work_review_and_withdraws_open_decisions()
    {
        TaskItem task = NewTask(WorkStatus.AwaitingDecision);
        WorkReview review = NewWorkReview(SARA);
        DecisionRequest decision = NewDecision(OMAR, isRequired: true);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [decision], true));

        ReviewTransition transition = reviewed.SetStatusByHand(WorkStatus.Done, NOW);

        Assert.Equal((WorkStatus.AwaitingDecision, WorkStatus.Done), (transition.PreviousStatus, transition.Status));
        Assert.True(review.Deliverables[0].IsOver);
        Assert.False(decision.IsOpen);
        Assert.Equal([decision], transition.WithdrawnDecisions);
        Assert.Equal([
            new ActivityChange(ActivityKind.DecisionWithdrawn, To: decision.CurrentRound.Question),
            new ActivityChange(ActivityKind.StatusChanged, nameof(WorkStatus.AwaitingDecision), nameof(WorkStatus.Done)),
        ], transition.Activity);
    }

    [Fact]
    public void Setting_an_open_status_by_hand_withdraws_waiting_decisions_when_leaving_Awaiting_decision_and_keeps_them_otherwise()
    {
        TaskItem awaitedTask = NewTask(WorkStatus.AwaitingDecision);
        DecisionRequest awaitedDecision = NewDecision(OMAR, isRequired: false);
        ReviewedTask awaited = new(awaitedTask, new TaskReviewState(null, [awaitedDecision], true));

        ReviewTransition leftAwaited = awaited.SetStatusByHand(WorkStatus.InProgress, NOW);

        Assert.Equal((WorkStatus.AwaitingDecision, WorkStatus.InProgress), (leftAwaited.PreviousStatus, leftAwaited.Status));
        Assert.Equal([awaitedDecision], leftAwaited.WithdrawnDecisions);
        Assert.False(awaitedDecision.IsWaiting);

        TaskItem sentBackTask = NewTask(WorkStatus.ChangesRequested);
        WorkReview review = NewWorkReview(SARA);
        review.Answer(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.RequestChanges, At = NOW });
        DecisionRequest waiting = NewDecision(OMAR, isRequired: false);
        ReviewedTask sentBack = new(sentBackTask, new TaskReviewState(review, [waiting], true));

        ReviewTransition movedToAwaiting = sentBack.SetStatusByHand(WorkStatus.InProgress, NOW);

        Assert.Equal((WorkStatus.ChangesRequested, WorkStatus.AwaitingDecision), (movedToAwaiting.PreviousStatus, movedToAwaiting.Status));
        Assert.Empty(movedToAwaiting.WithdrawnDecisions);
        Assert.True(waiting.IsWaiting);
    }

    [Fact]
    public void Cancelling_a_pending_Work_review_is_allowed_for_a_reviewer_who_can_edit_an_open_task_while_changing_it_is_not()
    {
        WorkReview review = NewWorkReview(SARA);
        ReviewViewer reviewerEditor = new(SARA, CanChange: true, IsTaskClosed: false);
        WorkReviewRights rights = review.RightsFor(reviewerEditor);

        Assert.True(rights.IsReviewer);
        Assert.False(rights.CanChange);
        Assert.True(rights.CanCancel);
        Assert.Equal(ReviewActionDenial.AuthorCannotReview, review.CheckChange(reviewerEditor));
        Assert.Null(review.CheckCancel(reviewerEditor));

        ReviewViewer closedViewer = new(AUTHOR, CanChange: true, IsTaskClosed: true);
        WorkReviewRights closedRights = review.RightsFor(closedViewer);

        Assert.False(closedRights.CanChange);
        Assert.False(closedRights.CanCancel);
        Assert.Equal(ReviewActionDenial.ClosedTaskNotReviewed, review.CheckChange(closedViewer));
        Assert.Equal(ReviewActionDenial.ClosedTaskNotReviewed, review.CheckCancel(closedViewer));
    }

    [Fact]
    public void Decision_request_capabilities_and_refusals_require_an_open_task()
    {
        DecisionRequest waiting = NewDecision(OMAR, isRequired: false);
        ReviewViewer closedEditor = new(AUTHOR, CanChange: true, IsTaskClosed: true);
        DecisionRights rights = waiting.RightsFor(closedEditor);

        Assert.False(rights.CanAnswer);
        Assert.False(rights.CanChange);
        Assert.False(rights.CanAskAgain);
        Assert.False(rights.CanWithdraw);
        Assert.False(rights.CanAttach);
        Assert.Equal(ReviewActionDenial.ClosedTaskNotReviewed, waiting.CheckChange(closedEditor));
        Assert.Equal(ReviewActionDenial.ClosedTaskNotReviewed, waiting.CheckWithdraw(closedEditor));
        Assert.Equal(ReviewActionDenial.ClosedTaskNotReviewed, waiting.CheckAttach(closedEditor, waiting.CurrentRound.Number));
    }

    [Theory]
    [InlineData(WorkStatus.InReview, true, ReviewActionDenial.StatusSetByReview)]
    [InlineData(WorkStatus.Done, false, ReviewActionDenial.RequiredDecisionOpen)]
    [InlineData(WorkStatus.Approved, false, ReviewActionDenial.RequiredDecisionOpen)]
    [InlineData(WorkStatus.InProgress, true, null)]
    public void Manual_status_checks_block_review_statuses_and_completing_past_required_decisions(WorkStatus status, bool hasWork, ReviewActionDenial? expected)
    {
        WorkReview? work = hasWork ? NewWorkReview(SARA) : null;
        DecisionRequest required = NewDecision(OMAR, isRequired: true);
        TaskReviewState state = new(work, [required], true);

        Assert.Equal(expected, state.CheckManualStatus(status));
    }

    private static TaskItem NewTask(WorkStatus status) => new() { Id = 1, Status = status };

    private static WorkReview NewWorkReview(params long[] reviewerIds)
    {
        WorkReview review = new() { TaskId = 1 };
        Deliverable deliverable = new();
        deliverable.Apply(new DeliverableTerms(string.Empty, false, reviewerIds, [], ApprovalRule.All, null));
        review.Add(deliverable, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        return review;
    }

    private static DecisionRequest NewDecision(long deciderId, bool isRequired)
    {
        DecisionRequest request = new() { TaskId = 1 };
        request.SetRequired(isRequired);
        request.Ask(DecisionTermsOf(deciderId), new DecisionStart(AUTHOR, NOW));
        return request;
    }

    private static DecisionTerms DecisionTermsOf(long deciderId) => new("Proceed?", string.Empty, [], deciderId, DateOnly.FromDateTime(NOW.UtcDateTime));
}
