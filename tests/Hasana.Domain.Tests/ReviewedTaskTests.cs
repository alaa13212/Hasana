using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class ReviewedTaskTests
{
    private const long AUTHOR = 1;
    private const long SARA = 2;
    private const long OMAR = 3;

    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly WorkingCalendar CALENDAR = new(new CalendarSettings([DayOfWeek.Monday], "UTC"), new FakeTimeProvider(NOW));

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
        Assert.Empty(transition.WithdrawnRequests);
    }

    [Fact]
    public void Approving_the_Work_review_closes_the_task_and_withdraws_non_required_open_decision_requests()
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(SARA);
        DecisionRequest optionalDecision = NewDecisionRequest(OMAR, isRequired: false);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [optionalDecision], true));

        ReviewTransition transition = reviewed.GiveVerdict(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        Assert.Equal((WorkStatus.InReview, WorkStatus.Approved), (transition.PreviousStatus, transition.Status));
        Assert.True(task.IsClosed);
        Assert.False(optionalDecision.IsOpen);
        Assert.Equal([optionalDecision], transition.WithdrawnRequests);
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

        ReviewTransition kept = sentBackReviewed.AskDecisionRequest(first, new DecisionAsking(DecisionTermsOf(OMAR), new DecisionStart(AUTHOR, NOW), false));

        Assert.Equal((WorkStatus.ChangesRequested, WorkStatus.ChangesRequested), (kept.PreviousStatus, kept.Status));
        Assert.Empty(kept.Activity);

        TaskItem handSetTask = NewTask(WorkStatus.ToDo);
        DecisionRequest second = new() { TaskId = 1 };
        ReviewedTask handSetReviewed = new(handSetTask, new TaskReviewState(null, [], true));

        ReviewTransition moved = handSetReviewed.AskDecisionRequest(second, new DecisionAsking(DecisionTermsOf(OMAR), new DecisionStart(AUTHOR, NOW), false));

        Assert.Equal((WorkStatus.ToDo, WorkStatus.AwaitingDecision), (moved.PreviousStatus, moved.Status));
        Assert.Equal(WorkStatus.AwaitingDecision, handSetTask.Status);
    }

    [Fact]
    public void Deciding_the_last_Decision_request_restores_the_Work_reviews_sent_back_status_when_the_task_was_awaiting_decision()
    {
        TaskItem task = NewTask(WorkStatus.AwaitingDecision);
        WorkReview review = NewWorkReview(SARA);
        review.Answer(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.RequestChanges, At = NOW });
        DecisionRequest decision = NewDecisionRequest(OMAR, isRequired: true);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [decision], true));

        ReviewTransition transition = reviewed.Decide(decision, new DecisionTaking(new DecisionAttempt(OMAR, DecisionOutcome.Answered, null, decision.Version, "Yes"), NOW));

        Assert.Equal((WorkStatus.AwaitingDecision, WorkStatus.ChangesRequested), (transition.PreviousStatus, transition.Status));
        Assert.Equal(WorkStatus.ChangesRequested, task.Status);
    }

    [Fact]
    public void Setting_a_closed_status_by_hand_ends_the_Work_review_and_withdraws_open_decision_requests()
    {
        TaskItem task = NewTask(WorkStatus.AwaitingDecision);
        WorkReview review = NewWorkReview(SARA);
        DecisionRequest decision = NewDecisionRequest(OMAR, isRequired: true);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [decision], true));

        ReviewTransition transition = reviewed.SetStatusByHand(WorkStatus.Done, NOW);

        Assert.Equal((WorkStatus.AwaitingDecision, WorkStatus.Done), (transition.PreviousStatus, transition.Status));
        Assert.True(review.Deliverables[0].IsOver);
        Assert.False(decision.IsOpen);
        Assert.Equal([decision], transition.WithdrawnRequests);
        Assert.Equal([
            new ActivityChange(ActivityKind.DecisionWithdrawn, To: decision.CurrentRound.Question),
            new ActivityChange(ActivityKind.StatusChanged, nameof(WorkStatus.AwaitingDecision), nameof(WorkStatus.Done)),
        ], transition.Activity);
    }

    [Fact]
    public void Setting_an_open_status_by_hand_withdraws_waiting_decision_requests_when_leaving_Awaiting_decision_and_keeps_them_otherwise()
    {
        TaskItem awaitedTask = NewTask(WorkStatus.AwaitingDecision);
        DecisionRequest awaitedDecision = NewDecisionRequest(OMAR, isRequired: false);
        ReviewedTask awaited = new(awaitedTask, new TaskReviewState(null, [awaitedDecision], true));

        ReviewTransition leftAwaited = awaited.SetStatusByHand(WorkStatus.InProgress, NOW);

        Assert.Equal((WorkStatus.AwaitingDecision, WorkStatus.InProgress), (leftAwaited.PreviousStatus, leftAwaited.Status));
        Assert.Equal([awaitedDecision], leftAwaited.WithdrawnRequests);
        Assert.False(awaitedDecision.IsWaiting);

        TaskItem sentBackTask = NewTask(WorkStatus.ChangesRequested);
        WorkReview review = NewWorkReview(SARA);
        review.Answer(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.RequestChanges, At = NOW });
        DecisionRequest waiting = NewDecisionRequest(OMAR, isRequired: false);
        ReviewedTask sentBack = new(sentBackTask, new TaskReviewState(review, [waiting], true));

        ReviewTransition movedToAwaiting = sentBack.SetStatusByHand(WorkStatus.InProgress, NOW);

        Assert.Equal((WorkStatus.ChangesRequested, WorkStatus.AwaitingDecision), (movedToAwaiting.PreviousStatus, movedToAwaiting.Status));
        Assert.Empty(movedToAwaiting.WithdrawnRequests);
        Assert.True(waiting.IsWaiting);
    }

    [Fact]
    public void Cancelling_a_pending_Work_review_is_allowed_for_a_reviewer_who_can_edit_an_open_task_while_changing_it_is_not()
    {
        WorkReview review = NewWorkReview(SARA);
        ReviewViewer reviewerEditor = new(SARA, CanChange: true, IsTaskClosed: false);
        WorkReviewRights rights = review.RightsFor(reviewerEditor);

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
        DecisionRequest waiting = NewDecisionRequest(OMAR, isRequired: false);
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
        Assert.Equal(ReviewActionDenial.ClosedTaskNotReviewed, waiting.CheckAskAgain(closedEditor));
        Assert.Equal(ReviewActionDenial.DecisionNotSentBack, waiting.CheckAskAgain(new ReviewViewer(AUTHOR, CanChange: true, IsTaskClosed: false)));
    }

    [Fact]
    public void Deliverable_capabilities_and_refusals_check_reviewer_round_and_closed_task()
    {
        WorkReview review = NewWorkReview(SARA);
        Deliverable deliverable = review.Deliverables[0];
        ReviewViewer author = new(AUTHOR, CanChange: true, IsTaskClosed: false);
        ReviewViewer reviewer = new(SARA, CanChange: true, IsTaskClosed: false);
        ReviewViewer closedAuthor = new(AUTHOR, CanChange: true, IsTaskClosed: true);

        DeliverableRights authorRights = deliverable.RightsFor(author);
        DeliverableRights reviewerRights = deliverable.RightsFor(reviewer);
        Assert.Equal((false, false, true), (authorRights.CanAnswer, authorRights.CanResubmit, authorRights.CanAttach));
        Assert.Equal((true, false, false), (reviewerRights.CanAnswer, reviewerRights.CanResubmit, reviewerRights.CanAttach));
        Assert.Equal(ReviewActionDenial.ReviewStillPending, deliverable.CheckResubmit(author));
        Assert.Equal(ReviewActionDenial.AuthorCannotReview, deliverable.CheckAttach(reviewer, 1));
        Assert.Equal(ReviewActionDenial.ReviewRoundOver, deliverable.CheckAttach(author, 0));
        Assert.Equal(ReviewActionDenial.ClosedTaskNotReviewed, deliverable.CheckAttach(closedAuthor, 1));
    }

    [Fact]
    public void Unanswered_reviewer_can_still_answer_an_approved_deliverable_while_its_round_is_not_over()
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = new() { TaskId = 1 };
        Deliverable deliverable = new();
        deliverable.Apply(new DeliverableTerms(string.Empty, false, [SARA, OMAR], [], ApprovalRule.AnyOne, null));
        review.Add(deliverable, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [], true));

        reviewed.GiveVerdict(deliverable, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        Assert.Equal(WorkStatus.Approved, task.Status);
        Assert.True(task.IsClosed);
        Assert.False(deliverable.IsOver);
        Assert.True(deliverable.RightsFor(new ReviewViewer(OMAR, CanChange: false, IsTaskClosed: task.IsClosed)).CanAnswer);
    }

    [Fact]
    public void A_reviewer_barred_from_the_task_is_offered_no_verdict_but_may_still_hand_or_decline()
    {
        DeliverableRights rights = NewWorkReview(SARA).Deliverables[0].RightsFor(new ReviewViewer(SARA, CanChange: false, IsTaskClosed: false, IsBarredFromReview: true));

        Assert.Equal((false, true, true), (rights.CanAnswer, rights.CanHand, rights.CanDecline));
    }

    [Fact]
    public void Changing_reviews_and_decision_requests_is_denied_when_viewer_cannot_change_the_task()
    {
        ReviewViewer readOnlyAuthor = new(AUTHOR, CanChange: false, IsTaskClosed: false);

        WorkReview review = NewWorkReview(SARA);
        WorkReviewRights reviewRights = review.RightsFor(readOnlyAuthor);
        Assert.False(reviewRights.CanChange);
        Assert.False(reviewRights.CanCancel);
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, review.CheckChange(readOnlyAuthor));
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, review.CheckCancel(readOnlyAuthor));

        Deliverable deliverable = review.Deliverables[0];
        DeliverableRights deliverableRights = deliverable.RightsFor(readOnlyAuthor);
        Assert.False(deliverableRights.CanResubmit);
        Assert.False(deliverableRights.CanAttach);
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, deliverable.CheckResubmit(readOnlyAuthor));
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, deliverable.CheckAttach(readOnlyAuthor, 1));

        DecisionRequest decision = NewDecisionRequest(OMAR, isRequired: false);
        DecisionRights decisionRights = decision.RightsFor(readOnlyAuthor);
        Assert.False(decisionRights.CanChange);
        Assert.False(decisionRights.CanAskAgain);
        Assert.False(decisionRights.CanWithdraw);
        Assert.False(decisionRights.CanAttach);
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, decision.CheckChange(readOnlyAuthor));
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, decision.CheckAskAgain(readOnlyAuthor));
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, decision.CheckWithdraw(readOnlyAuthor));
        Assert.Equal(ReviewActionDenial.ProjectChangeNotAllowed, decision.CheckAttach(readOnlyAuthor, 1));
    }

    [Fact]
    public void Cancelling_resubmitting_changing_and_attachment_updates_compute_status_transitions()
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(SARA);
        Deliverable deliverable = review.Deliverables[0];
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [], true));

        ReviewTransition cancelled = reviewed.CancelWork(NOW);
        Assert.Equal((WorkStatus.InReview, WorkStatus.InProgress), (cancelled.PreviousStatus, cancelled.Status));
        Assert.Contains(new ActivityChange(ActivityKind.ReviewCancelled), cancelled.Activity);

        ReviewTransition resubmitted = reviewed.Resubmit(new Resubmission(
            deliverable,
            new DeliverableTerms(string.Empty, false, [SARA], [], ApprovalRule.All, null),
            new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false)));
        Assert.Equal((WorkStatus.InProgress, WorkStatus.InReview), (resubmitted.PreviousStatus, resubmitted.Status));

        ReviewTransition changed = reviewed.ChangeWork(() => review.Change(deliverable, new DeliverableTerms(string.Empty, false, [SARA, OMAR], [], ApprovalRule.AnyOne, null)), NOW);
        Assert.Contains(new ActivityChange(ActivityKind.ReviewChanged), changed.Activity);

        reviewed.GiveVerdict(deliverable, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        Assert.Equal(WorkStatus.Approved, task.Status);

        ReviewTransition attachmentRemoved = reviewed.ChangeRoundAttachments(deliverable, new RoundAttachmentChange(new ActivityChange(ActivityKind.ReviewAttachmentRemoved, From: "a.png"), CALENDAR));
        Assert.Equal((WorkStatus.Approved, WorkStatus.InReview), (attachmentRemoved.PreviousStatus, attachmentRemoved.Status));
    }

    [Fact]
    public void A_sent_back_Deliverable_holds_up_the_task_only_while_its_Expected_deliverable_is_needed()
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(SARA);
        ExpectedDeliverable item = new() { Name = "Hero", NamedApprover = ExpectedApprover.Person(SARA) };
        item.Ask(review.Deliverables[0]);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [], false) { Expected = [item] });
        reviewed.GiveVerdict(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.RequestChanges, At = NOW });
        item.Follow();

        ExpectedChange dismissal = ExpectedChange.Of(reviewed.Reviews, [item]);
        item.MarkNotNeeded("Gone", OMAR);
        ReviewTransition dismissed = reviewed.ChangeExpected(dismissal, NOW);
        Assert.Equal((WorkStatus.ChangesRequested, WorkStatus.InProgress), (dismissed.PreviousStatus, dismissed.Status));

        ExpectedChange puttingBack = ExpectedChange.Of(reviewed.Reviews, [item]);
        item.Follow();
        ReviewTransition putBack = reviewed.ChangeExpected(puttingBack, NOW);
        Assert.Equal((WorkStatus.InProgress, WorkStatus.ChangesRequested), (putBack.PreviousStatus, putBack.Status));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_objection_set_aside_leaves_the_review_unapproved_until_somebody_approves(bool isAskedAgain)
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(ApprovalRule.AnyOne, SARA, OMAR);
        Deliverable approved = review.Deliverables[0];
        Deliverable objected = new();
        review.Add(objected, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        objected.Apply(new DeliverableTerms("Logo", false, [SARA], [], ApprovalRule.All, null));
        ExpectedDeliverable item = new() { Name = "Logo", NamedApprover = ExpectedApprover.Person(SARA) };
        item.Ask(objected);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [], true) { Expected = [item] });
        reviewed.GiveVerdict(objected, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Reject, At = NOW });
        reviewed.GiveVerdict(approved, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        item.Follow();
        ExpectedChange dismissal = ExpectedChange.Of(reviewed.Reviews, [item]);
        item.MarkNotNeeded("Gone", OMAR);

        ReviewTransition dismissed = reviewed.ChangeExpected(dismissal, NOW);
        Assert.Equal((WorkStatus.ReviewRejected, WorkStatus.InProgress, ReviewState.Withdrawn), (dismissed.PreviousStatus, dismissed.Status, review.State));
        Assert.Null(reviewed.CheckManualStatus(WorkStatus.Done));

        reviewed.GiveVerdict(approved, new ReviewVerdict { ReviewerId = OMAR, Kind = Verdict.Comment, At = NOW });
        reviewed.DeclineWork(approved, new ReviewDeclining(OMAR, "Busy", NOW));
        Assert.Equal(WorkStatus.InProgress, task.Status);

        if (isAskedAgain)
            reviewed.Resubmit(new Resubmission(approved, new DeliverableTerms(string.Empty, false, [SARA], [], ApprovalRule.All, null), new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: true)));
        else
        {
            reviewed.ChangeRoundAttachments(approved, new RoundAttachmentChange(new ActivityChange(ActivityKind.ReviewAttachmentRemoved, From: "a.png"), CALENDAR));
            Assert.Equal(WorkStatus.InReview, task.Status);
            reviewed.GiveVerdict(approved, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        }

        Assert.Equal((WorkStatus.Approved, ReviewState.Approved), (task.Status, review.State));
    }

    [Fact]
    public void An_objection_put_back_and_answered_no_longer_holds_the_review_back()
    {
        WorkReview review = NewWorkReview(SARA);
        Deliverable objected = review.Deliverables[0];
        Deliverable waiting = new();
        review.Add(waiting, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        waiting.Apply(new DeliverableTerms("Banner", false, [OMAR], [], ApprovalRule.All, null));
        review.Answer(objected, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Reject, At = NOW });

        review.SetAside(objected, NOW);
        Assert.True(review.IsObjectionSetAside);
        review.TakeUp(objected);
        review.Submit(objected, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        review.Answer(objected, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        review.SetAside(waiting, NOW);

        Assert.Equal(ReviewOutcome.Approved, review.Outcome);
    }

    [Fact]
    public void A_deliverable_let_go_and_asked_about_again_is_not_set_aside()
    {
        WorkReview review = NewWorkReview(SARA);
        Deliverable deliverable = review.Deliverables[0];
        review.SetAside(deliverable, NOW);
        deliverable.IsLetGo = true;
        Assert.True(deliverable.IsSetAside);

        review.Submit(deliverable, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));

        Assert.False(deliverable.IsSetAside);
    }

    [Fact]
    public void Setting_aside_what_nobody_objected_to_approves_the_rest()
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(SARA);
        Deliverable cancelled = new();
        review.Add(cancelled, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        cancelled.Apply(new DeliverableTerms("Logo", false, [OMAR], [], ApprovalRule.All, null));
        ExpectedDeliverable item = new() { Name = "Logo", NamedApprover = ExpectedApprover.Person(OMAR) };
        item.Ask(cancelled);
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [], true) { Expected = [item] });
        reviewed.GiveVerdict(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        reviewed.CancelWork(NOW);
        item.Follow();
        ExpectedChange dismissal = ExpectedChange.Of(reviewed.Reviews, [item]);
        item.MarkNotNeeded("Gone", OMAR);

        reviewed.ChangeExpected(dismissal, NOW);

        Assert.Equal(WorkStatus.Approved, task.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_approval_waits_for_what_is_missing_before_it_completes_or_returns_the_task(bool isHandedOff)
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(SARA);
        ExpectedDeliverable item = new() { Name = "Logo" };
        ChainReturn? chainReturn = isHandedOff ? new ChainReturn(7, OMAR, 8, new HashSet<long> { SARA }) : null;
        ReviewedTask reviewed = new(task, new TaskReviewState(review, [], true) { Expected = [item], Return = chainReturn });

        reviewed.GiveVerdict(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        Assert.Equal((WorkStatus.InProgress, true, null), (task.Status, review.IsReturnHeld, review.ReturnedAt));

        ExpectedChange dismissal = ExpectedChange.Of(reviewed.Reviews, [item]);
        item.MarkNotNeeded("Gone", OMAR);
        reviewed.ChangeExpected(dismissal, NOW);

        Assert.Equal((isHandedOff ? WorkStatus.InProgress : WorkStatus.Approved, false), (task.Status, review.IsReturnHeld));
        Assert.Equal(isHandedOff ? NOW : null, review.ReturnedAt);
    }

    [Theory]
    [InlineData(SARA, 7, true)]
    [InlineData(OMAR, 7, false)]
    [InlineData(OMAR, 5, false)]
    [InlineData(OMAR, 9, true)]
    [InlineData(SARA, 9, true)]
    [InlineData(SARA, null, false)]
    public void An_approval_that_waited_returns_the_task_along_the_hand_off_that_is_the_last_then(long approverId, int? lastHandOffId, bool isReturned)
    {
        (ReviewedTask reviewed, ExpectedDeliverable item) = ApprovedWhileMissing(approverId);
        ChainReturn? last = lastHandOffId is { } id ? new ChainReturn(id, OMAR, 8, new HashSet<long> { id == 7 ? SARA : AUTHOR }) : null;

        ReviewTransition settled = Settle(new ReviewedTask(reviewed.Task, reviewed.Reviews with { Return = last }), item);

        Assert.Equal((isReturned ? WorkStatus.InProgress : WorkStatus.Approved, isReturned ? last : null), (settled.Status, settled.Return));
    }

    [Fact]
    public void An_approval_that_waits_still_returns_the_task_after_an_approved_deliverable_became_optional()
    {
        TaskItem task = NewTask(WorkStatus.InReview);
        WorkReview review = NewWorkReview(SARA);
        Deliverable copy = new();
        review.Add(copy, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        copy.Apply(new DeliverableTerms("Copy", false, [SARA], [], ApprovalRule.All, null));
        ExpectedDeliverable item = new() { Name = "Logo" };
        ChainReturn chainReturn = new(7, OMAR, 8, new HashSet<long> { SARA });
        TaskReviewState state = new(review, [], true) { Expected = [item], Return = chainReturn };
        foreach (Deliverable deliverable in review.Deliverables)
            new ReviewedTask(task, state).GiveVerdict(deliverable, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        new ReviewedTask(task, state).ChangeWork(() => review.Change(copy, new DeliverableTerms("Copy", true, [SARA], [], ApprovalRule.All, null)), NOW);
        ReviewTransition settled = Settle(new ReviewedTask(task, state), item);

        Assert.Equal((WorkStatus.InProgress, chainReturn), (settled.Status, settled.Return));
    }

    [Fact]
    public void An_approval_that_waited_and_was_taken_back_leaves_the_next_one_to_return_nothing_by_itself()
    {
        (ReviewedTask reviewed, ExpectedDeliverable item) = ApprovedWhileMissing(SARA);
        ReviewedTask later = new(reviewed.Task, reviewed.Reviews with { Return = new ChainReturn(9, OMAR, 8, new HashSet<long> { AUTHOR }) });
        WorkReview review = later.Reviews.Work!;
        later.Resubmit(new Resubmission(review.Deliverables[0], new DeliverableTerms(string.Empty, false, [SARA], [], ApprovalRule.All, null), new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false)));
        Assert.False(review.IsReturnHeld);

        Settle(new ReviewedTask(later.Task, later.Reviews), item);
        ReviewTransition approved = new ReviewedTask(later.Task, later.Reviews).GiveVerdict(review.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        Assert.Equal((WorkStatus.Approved, null), (approved.Status, approved.Return));
    }

    [Fact]
    public void Changing_and_withdrawing_a_Decision_request_update_status_and_activity()
    {
        TaskItem task = NewTask(WorkStatus.AwaitingDecision);
        DecisionRequest decision = NewDecisionRequest(OMAR, isRequired: true);
        ReviewedTask reviewed = new(task, new TaskReviewState(null, [decision], true));

        ReviewTransition changed = reviewed.ChangeDecisionRequest(decision, new DecisionChange(DecisionTermsOf(OMAR), false, NOW));
        Assert.Equal([new ActivityChange(ActivityKind.DecisionChanged, To: "Proceed?")], changed.Activity);

        ReviewTransition withdrawn = reviewed.WithdrawDecisionRequest(decision, NOW);
        Assert.Equal((WorkStatus.AwaitingDecision, WorkStatus.InProgress), (withdrawn.PreviousStatus, withdrawn.Status));
        Assert.Equal([decision], withdrawn.WithdrawnRequests);
    }

    [Theory]
    [InlineData(WorkStatus.InReview, true, ReviewActionDenial.StatusNotSetByHand)]
    [InlineData(WorkStatus.Approved, false, ReviewActionDenial.StatusNotSetByHand)]
    [InlineData(WorkStatus.AwaitingDecision, false, ReviewActionDenial.StatusNotSetByHand)]
    [InlineData(WorkStatus.Rejected, false, ReviewActionDenial.StatusNotSetByHand)]
    [InlineData(WorkStatus.Done, false, ReviewActionDenial.RequiredDecisionOpen)]
    [InlineData(WorkStatus.ToDo, false, ReviewActionDenial.ReviewOrDecisionOpen)]
    public void Manual_status_checks_allow_only_the_hand_set_statuses_while_no_review_or_decision_is_open(WorkStatus to, bool hasWork, ReviewActionDenial? expected)
    {
        WorkReview? work = hasWork ? NewWorkReview(SARA) : null;
        DecisionRequest required = NewDecisionRequest(OMAR, isRequired: true);
        ReviewedTask reviewed = new(NewTask(WorkStatus.InProgress), new TaskReviewState(work, [required], true));

        Assert.Equal(expected, reviewed.CheckManualStatus(to));
    }

    [Fact]
    public void An_open_request_that_is_not_required_does_not_stop_completing_but_does_stop_other_moves()
    {
        ReviewedTask reviewed = new(NewTask(WorkStatus.AwaitingDecision), new TaskReviewState(null, [NewDecisionRequest(OMAR, isRequired: false)], true));

        Assert.Null(reviewed.CheckManualStatus(WorkStatus.Done));
        Assert.Equal(ReviewActionDenial.ReviewOrDecisionOpen, reviewed.CheckManualStatus(WorkStatus.InProgress));
    }

    [Fact]
    public void An_open_review_stops_completing_even_when_no_request_is_open()
    {
        ReviewedTask reviewed = new(NewTask(WorkStatus.InReview), new TaskReviewState(NewWorkReview(SARA), [], true));

        Assert.Equal(ReviewActionDenial.ReviewOrDecisionOpen, reviewed.CheckManualStatus(WorkStatus.Done));
    }

    [Theory]
    [InlineData(WorkStatus.Done, WorkStatus.ToDo)]
    [InlineData(WorkStatus.ToDo, WorkStatus.Done)]
    [InlineData(WorkStatus.InProgress, WorkStatus.Done)]
    public void Manual_status_checks_allow_the_simple_path_in_any_order_without_reviews(WorkStatus from, WorkStatus to) =>
        Assert.Null(new ReviewedTask(NewTask(from), new TaskReviewState(null, [], true)).CheckManualStatus(to));

    [Fact]
    public void A_task_declined_without_a_review_is_reopened_by_hand() =>
        Assert.Null(new ReviewedTask(NewTask(WorkStatus.Rejected), new TaskReviewState(null, [], true)).CheckManualStatus(WorkStatus.InProgress));

    [Fact]
    public void A_task_a_review_approved_is_not_reopened_by_hand()
    {
        WorkReview approved = NewWorkReview(SARA);
        approved.Answer(approved.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, Comment = string.Empty, At = NOW });
        ReviewedTask reviewed = new(NewTask(WorkStatus.Approved), new TaskReviewState(approved, [], true));

        Assert.True(reviewed.IsClosedByReview);
        Assert.Equal(ReviewActionDenial.ClosedByReviewNotReopened, reviewed.CheckManualStatus(WorkStatus.ToDo));
    }

    [Fact]
    public void A_task_a_review_closed_as_rejected_is_not_reopened_by_hand()
    {
        WorkReview rejected = NewWorkReview(SARA);
        rejected.Answer(rejected.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Reject, Comment = "No", At = NOW });
        ReviewedTask reviewed = new(NewTask(WorkStatus.Rejected), new TaskReviewState(rejected, [], true));

        Assert.True(reviewed.IsClosedByReview);
        Assert.Equal(ReviewActionDenial.ClosedByReviewNotReopened, reviewed.CheckManualStatus(WorkStatus.ToDo));
    }

    [Theory]
    [InlineData(WorkStatus.InProgress, null)]
    [InlineData(WorkStatus.Rejected, null)]
    [InlineData(WorkStatus.ToDo, ReviewActionDenial.ReviewOrDecisionOpen)]
    [InlineData(WorkStatus.Done, ReviewActionDenial.RejectedWorkNotCompleted)]
    public void A_Review_rejected_task_is_reworked_or_closed_as_rejected_and_nothing_else(WorkStatus to, ReviewActionDenial? expected)
    {
        WorkReview rejected = NewWorkReview(SARA);
        rejected.Answer(rejected.Deliverables[0], new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Reject, Comment = "No", At = NOW });
        Assert.Equal(ReviewOutcome.Rejected, rejected.Outcome);

        Assert.Equal(expected, new ReviewedTask(NewTask(WorkStatus.ReviewRejected), new TaskReviewState(rejected, [], true)).CheckManualStatus(to));
    }

    [Theory]
    [InlineData(ApprovalRule.AnyOne, false)]
    [InlineData(ApprovalRule.All, true)]
    public void After_approval_no_longer_completes_tasks_a_changed_verdict_brings_a_withdrawn_Decision_request_back_only_when_it_opens_the_task(ApprovalRule rule, bool isOpened)
    {
        WorkReview review = NewWorkReview(rule, SARA, OMAR);
        Deliverable deliverable = review.Deliverables[0];
        review.Answer(deliverable, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        review.Answer(deliverable, new ReviewVerdict { ReviewerId = OMAR, Kind = Verdict.Approve, At = NOW });
        DecisionRequest decision = NewDecisionRequest(OMAR, isRequired: false);
        decision.Withdraw(NOW);
        TaskItem task = NewTask(WorkStatus.InReview);
        task.SetStatus(WorkStatus.Approved, NOW);
        ReviewVerdict comment = new() { ReviewerId = SARA, Kind = Verdict.Comment, Comment = "Wait", At = NOW.AddHours(1) };

        new ReviewedTask(task, new TaskReviewState(review, [decision], false)).ChangeVerdict(new VerdictChange(deliverable, comment, CALENDAR));

        Assert.Equal((isOpened, isOpened), (decision.IsOpen, !task.IsClosed));
    }

    /// <summary>A task whose review <paramref name="approverId" /> approved while a Logo is missing, after hand-off 7, which Sara's Approve returns it along.</summary>
    private static (ReviewedTask Reviewed, ExpectedDeliverable Item) ApprovedWhileMissing(long approverId)
    {
        WorkReview review = NewWorkReview(approverId);
        ExpectedDeliverable item = new() { Name = "Logo" };
        ReviewedTask reviewed = new(NewTask(WorkStatus.InReview), new TaskReviewState(review, [], true) { Expected = [item], Return = new ChainReturn(7, OMAR, 8, new HashSet<long> { SARA }) });
        reviewed.GiveVerdict(review.Deliverables[0], new ReviewVerdict { ReviewerId = approverId, Kind = Verdict.Approve, At = NOW });
        return (reviewed, item);
    }

    /// <summary>Marks <paramref name="item" />, the last one missing, Not needed.</summary>
    private static ReviewTransition Settle(ReviewedTask reviewed, ExpectedDeliverable item)
    {
        ExpectedChange change = ExpectedChange.Of(reviewed.Reviews, [item]);
        item.MarkNotNeeded("Gone", OMAR);
        return reviewed.ChangeExpected(change, NOW);
    }

    private static TaskItem NewTask(WorkStatus status) => new() { Id = 1, Status = status };

    private static WorkReview NewWorkReview(params long[] reviewerIds) => NewWorkReview(ApprovalRule.All, reviewerIds);

    private static WorkReview NewWorkReview(ApprovalRule rule, params long[] reviewerIds)
    {
        WorkReview review = new() { TaskId = 1 };
        Deliverable deliverable = new();
        deliverable.Apply(new DeliverableTerms(string.Empty, false, reviewerIds, [], rule, null));
        review.Add(deliverable, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        return review;
    }

    private static DecisionRequest NewDecisionRequest(long deciderId, bool isRequired)
    {
        DecisionRequest request = new() { TaskId = 1 };
        request.SetRequired(isRequired);
        request.Ask(DecisionTermsOf(deciderId), new DecisionStart(AUTHOR, NOW));
        return request;
    }

    private static DecisionTerms DecisionTermsOf(long deciderId) => new("Proceed?", string.Empty, [], deciderId, new ReviewDue(DateOnly.FromDateTime(NOW.UtcDateTime), ReviewDue.DEFAULT_WORKING_DAYS));
}
