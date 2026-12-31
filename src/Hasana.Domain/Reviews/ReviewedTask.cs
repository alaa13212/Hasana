using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>Applies review and decision changes to a task and computes the resulting status transition, activity entries and withdrawals.</summary>
public readonly record struct ReviewedTask(TaskItem Task, TaskReviewState Reviews)
{
    /// <summary>Whether the task's Work review closed it, as Approved or as Rejected after a rejection: only a new round of the review reopens it.</summary>
    public bool IsClosedByReview => Reviews.Work?.IsClosing(Task.Status) ?? false;

    /// <summary>Whether any Decision request is open or any deliverable waits on its reviewers.</summary>
    private bool IsWaitedOn => Reviews.HasOpenDecision || Reviews.Work is { IsPending: true };

    private bool IsApprovedBefore { get; } = Reviews.IsWorkApproved;

    private IReadOnlyList<Deliverable> ApprovedBefore { get; } = Reviews.Work?.Approved ?? [];

    /// <summary>Applies a newly requested Work review and moves the task to the status the reviews come to.</summary>
    public ReviewTransition RequestWork(WorkReview added, DateTimeOffset now) =>
        FollowReviews(Reviews with { Work = added }, new TransitionLog(Task, now));

    /// <summary>
    ///     Asks for what <paramref name="asked" /> names on the task's Work review at <paramref name="now" />, new deliverables and next rounds of those it has, and moves the
    ///     task to the status the reviews come to unless all of it is optional.
    /// </summary>
    public ReviewTransition AskWork(IReadOnlyList<Resubmission> asked, DateTimeOffset now)
    {
        WorkReview review = Reviews.Work!;
        bool isAnyAdded = false;
        foreach (Resubmission asking in asked)
        {
            if (review.Deliverables.Contains(asking.Deliverable))
            {
                review.Change(asking.Deliverable, asking.Terms);
                review.Submit(asking.Deliverable, asking.Start);
                continue;
            }

            isAnyAdded = true;
            asking.Deliverable.Apply(asking.Terms);
            review.Add(asking.Deliverable, asking.Start);
        }

        TransitionLog log = new(Task, now, isAnyAdded ? [new(ActivityKind.ReviewChanged)] : []) { IsNewRound = true };
        return asked.All(asking => asking.Deliverable.IsOptional) ? log.ToTransition(Reviews) : FollowReviews(Reviews, log);
    }

    /// <summary>Applies <paramref name="change" /> to the task's Work review and follows the resulting review status when any round stands.</summary>
    public ReviewTransition ChangeWork(Action change, DateTimeOffset now)
    {
        WorkStatus before = Reviews.Status;
        List<Deliverable> asked = Reviews.Work!.Deliverables.ToList();
        List<Deliverable> waited = asked.Where(deliverable => deliverable is { IsOptional: false, IsPending: true }).ToList();
        change();
        TransitionLog log = new(Task, now, [new(ActivityKind.ReviewChanged)]);
        List<Deliverable> kept = Reviews.Work.Deliverables;
        foreach (ReviewRound round in asked.Except(kept).SelectMany(deliverable => deliverable.Rounds))
            round.EndAsks(new AskEnd(AskEnding.TakenBack, now));

        ReviewTransition transition = kept.Any(deliverable => !deliverable.IsOver)
            ? FollowReviewsFrom(before, log)
            : log.ToTransition(Reviews);
        return transition with { IsCalledOff = waited.Any(deliverable => deliverable.IsOptional || !kept.Contains(deliverable)) };
    }

    /// <summary>Cancels the pending Work review and moves the task back when it was waiting on the review.</summary>
    public ReviewTransition CancelWork(DateTimeOffset now)
    {
        WorkReview review = Reviews.Work!;
        bool didWait = review.IsWaiting;
        review.Cancel(now);
        TransitionLog log = new(Task, now, [new(ActivityKind.ReviewCancelled)]);
        ReviewTransition transition = didWait && review.IsWithdrawn ? FollowReviews(Reviews, log) : log.ToTransition(Reviews);
        return transition with { IsCalledOff = true };
    }

    /// <summary>Submits the next round of a deliverable and updates the task's status when it is not optional.</summary>
    public ReviewTransition Resubmit(Resubmission resubmission) => AskWork([resubmission], resubmission.Start.At);

    /// <summary>
    ///     Follows <paramref name="change" />, made at <paramref name="now" /> to Expected deliverables: the review does without the Deliverable of one that is Not needed, gone or stands otherwise now, and
    ///     waits again for that of one put back. Letting go of one that somebody objected to never approves the review. An approved task that waited only for what was missing
    ///     completes or returns once nothing is.
    /// </summary>
    public ReviewTransition ChangeExpected(ExpectedChange change, DateTimeOffset now)
    {
        foreach ((ExpectedDeliverable item, ExpectedState stood, Deliverable? deliverable) in change.Before)
        {
            if (item.Deliverable is { } current)
                current.IsLetGo = false;

            if (deliverable is null || Reviews.Work is not { } review || !review.Deliverables.Contains(deliverable))
                continue;

            deliverable.IsLetGo = Reviews.ExpectedAs(deliverable) is null;
            if (item.State == ExpectedState.NotNeeded || deliverable.IsLetGo)
                review.SetAside(deliverable, now);
            else if (stood == ExpectedState.NotNeeded)
                review.TakeUp(deliverable);
        }

        return FollowReviewsFrom(change.Status, new TransitionLog(Task, now)) with { IsCalledOff = true };
    }

    /// <summary>
    ///     Takes over what GitHub says of a deliverable's pull request, starting the next round where it calls for one, and follows
    ///     any resulting change in review status.
    /// </summary>
    public ReviewTransition Mirror(Deliverable deliverable, PullRequestReading reading)
    {
        WorkStatus before = Reviews.Status;
        WorkReview review = Reviews.Work!;
        DateTimeOffset now = reading.Calendar.Now;
        bool isNewRound = deliverable.CallsForNewRound(reading.Snapshot);
        if (isNewRound)
        {
            ReviewRound last = deliverable.CurrentRound;
            RoundStart start = new(last.AuthorId, now, last.ShouldKeepApprovals, Due: ReviewDue.Again(reading.Calendar, last.DueWorkingDays)) { IsStartedByGitHub = true };
            review.Submit(deliverable, start.MirroredIn(Task.Project, reading));
        }
        else
            review.Mirror(deliverable, reading);

        return FollowReviewsFrom(before, new TransitionLog(Task, now) { IsNewRound = isNewRound });
    }

    /// <summary>Records a reviewer's verdict on a deliverable and follows any resulting change in review status.</summary>
    public ReviewTransition GiveVerdict(Deliverable deliverable, ReviewVerdict verdict)
    {
        WorkStatus before = Reviews.Status;
        Reviews.Work!.Answer(deliverable, verdict);
        if (verdict.Kind != Verdict.Comment)
            deliverable.CurrentRound.AnswerSettledAsk(Askee.OfPerson(verdict.ReviewerId), verdict.At);

        return FollowReviewsFrom(before, new TransitionLog(Task, verdict.At));
    }

    /// <summary>
    ///     Records the verdict a reviewer gives in place of the one they gave before on the same round, and follows any resulting change in review
    ///     status as if the first had not been given; a task that opens again has the Decision requests back that were withdrawn as it closed.
    /// </summary>
    public ReviewTransition ChangeVerdict(VerdictChange change)
    {
        (Deliverable deliverable, ReviewVerdict verdict, WorkingCalendar calendar) = change;
        WorkReview review = Reviews.Work!;
        WorkStatus before = Reviews.Status;
        ReviewOutcome outcome = review.Outcome;
        ReviewOutcome part = deliverable.Outcome;
        bool didWait = Reviews.IsAwaited && !Task.IsClosed;
        DateTimeOffset? closedAt = Task.ClosedAt;
        bool isPendingBefore = deliverable.IsPending;
        ReviewVerdict replaced = deliverable.AnswerOf(verdict.ReviewerId)!;
        IReadOnlyDictionary<Deliverable, DateTimeOffset> ended = review.OpenEndedByRule();
        review.TakeBack(deliverable, verdict.ReviewerId);
        bool isWaitedOn = Reviews.IsAwaited;
        verdict.IsChange = true;
        review.Answer(deliverable, verdict);
        if (verdict.Kind == Verdict.Comment)
            deliverable.CurrentRound.ReopenAnsweredAsk(Askee.OfPerson(verdict.ReviewerId));

        foreach ((Deliverable other, DateTimeOffset end) in ended.Where(pair => review.Outcome == outcome && (pair.Key != deliverable || deliverable.Outcome == part)))
            review.SetEndByRule(other, end);

        if (!isPendingBefore && deliverable.IsPending)
            deliverable.CurrentRound.StartDueOver(calendar);

        if (closedAt is not null && Reviews.Status != before && !Reviews.Status.IsClosed())
            UndoWithdraw(Reviews.DecisionRequests.Where(decision => decision.CurrentRound.EndedAt == closedAt));

        return FollowReviewsFrom(before, new TransitionLog(Task, verdict.At)) with { WaitedSince = isWaitedOn && !didWait ? replaced.At : null };
    }

    /// <summary>Records an attachment change on a deliverable's current round and follows any resulting change in review status.</summary>
    public ReviewTransition ChangeRoundAttachments(Deliverable deliverable, RoundAttachmentChange change)
    {
        WorkStatus before = Reviews.Status;
        bool isApprovedBefore = !deliverable.IsOver && deliverable.Outcome == ReviewOutcome.Approved;
        Reviews.Work!.ChangeAttachments(deliverable);
        if (isApprovedBefore && deliverable.IsPending)
            deliverable.CurrentRound.StartDueOver(change.Calendar);

        return FollowReviewsFrom(before, new TransitionLog(Task, change.Calendar.Now, [change.Entry]));
    }

    /// <summary>Routes an unrouted team deliverable to a teammate and records the activity entry.</summary>
    public ReviewTransition RouteWork(Deliverable deliverable, ReviewRouting routing)
    {
        Askee team = Askee.OfTeam(deliverable.TeamId!.Value);
        Reviews.Work!.Route(deliverable, routing.TargetId);
        deliverable.CurrentRound.PassAsk(new AskPassing(team, Askee.OfPerson(routing.TargetId), AskEnding.Routed, new AskMoment(Task, routing.At)) { IsAwaited = deliverable.IsWaitingOn(routing.TargetId) });
        return Unchanged(Reviews, [new(ActivityKind.ReviewRouted, From: routing.TeamName, To: deliverable.Name, TargetId: routing.TargetId)]);
    }

    /// <summary>Removes a declining reviewer from a deliverable and follows any resulting change in review status.</summary>
    public ReviewTransition DeclineWork(Deliverable deliverable, ReviewDeclining declining)
    {
        WorkStatus before = Reviews.Status;
        deliverable.CurrentRound.EndAsk(Askee.OfPerson(declining.PersonId), new AskEnd(AskEnding.Declined, declining.At));
        Reviews.Work!.Decline(deliverable, declining.PersonId);
        return FollowReviewsFrom(before, new TransitionLog(Task, declining.At, [new(ActivityKind.ReviewDeclined, From: deliverable.Name, To: declining.Comment)]));
    }

    /// <summary>Leaves the reviews as they are, for a person they name who was deactivated or reactivated, or became the assignee or no longer is.</summary>
    public ReviewTransition FollowPeople() => Unchanged(Reviews, []);

    /// <summary>Hands a deliverable review from one teammate to another and records the activity entry.</summary>
    public ReviewTransition HandWork(Deliverable deliverable, ReviewHandOff handOff)
    {
        Reviews.Work!.Hand(deliverable, handOff);
        deliverable.CurrentRound.PassAsk(new AskPassing(Askee.OfPerson(handOff.FromPersonId), Askee.OfPerson(handOff.ToPersonId), AskEnding.HandedOver, new AskMoment(Task, handOff.At))
        {
            IsAwaited = deliverable.IsWaitingOn(handOff.ToPersonId),
        });
        return Unchanged(Reviews, [new(ActivityKind.ReviewHanded, To: deliverable.Name, TargetId: handOff.ToPersonId)]);
    }

    /// <summary>Routes an unrouted team Decision request to a teammate and records the activity entry.</summary>
    public ReviewTransition RouteDecision(DecisionRequest request, ReviewRouting routing)
    {
        Askee team = Askee.OfTeam(request.CurrentRound.TeamId!.Value);
        request.Route(routing.TargetId);
        request.CurrentRound.PassAsk(new AskPassing(team, Askee.OfPerson(routing.TargetId), AskEnding.Routed, new AskMoment(Task, routing.At)) { IsAwaited = request.IsWaiting });
        return Unchanged(Reviews, [new(ActivityKind.DecisionRouted, From: routing.TeamName, To: request.CurrentRound.Question, TargetId: routing.TargetId)]);
    }

    /// <summary>Asks a Decision request and moves the task to Awaiting decision unless a Work review holds it sent back.</summary>
    public ReviewTransition AskDecisionRequest(DecisionRequest request, DecisionAsking asking)
    {
        request.SetRequired(asking.IsRequired);
        request.Ask(asking.Terms, asking.Start);
        TaskReviewState asked = Reviews with { DecisionRequests = Reviews.DecisionRequests.Append(request).Distinct().ToList() };
        if (Task.Status is WorkStatus.ChangesRequested or WorkStatus.ReviewRejected)
            return Unchanged(asked, []);

        TransitionLog log = new(Task, asking.Start.At);
        log.MoveStatus(WorkStatus.AwaitingDecision);
        return log.ToTransition(asked);
    }

    /// <summary>Changes an open Decision request and follows any resulting change in review status.</summary>
    public ReviewTransition ChangeDecisionRequest(DecisionRequest request, DecisionChange change)
    {
        WorkStatus before = Reviews.Status;
        request.SetRequired(change.IsRequired);
        request.Change(change.Terms);
        return FollowReviewsFrom(before, new TransitionLog(Task, change.At, [new(ActivityKind.DecisionChanged, To: change.Terms.Question)]));
    }

    /// <summary>Records a decider's answer and follows any resulting change in review status.</summary>
    public ReviewTransition Decide(DecisionRequest request, DecisionTaking taking)
    {
        WorkStatus before = Reviews.Status;
        request.Decide(taking.Attempt, taking.At);
        return FollowReviewsFrom(before, new TransitionLog(Task, taking.At));
    }

    /// <summary>Withdraws an open Decision request and follows any resulting change in review status.</summary>
    public ReviewTransition WithdrawDecisionRequest(DecisionRequest request, DateTimeOffset now)
    {
        WorkStatus before = Reviews.Status;
        TransitionLog log = new(Task, now);
        log.Withdraw([request]);
        return FollowReviewsFrom(before, log) with { IsCalledOff = true };
    }

    /// <summary>Moves the task to a status set by hand, ending Work review rounds and withdrawing Decision requests as required.</summary>
    public ReviewTransition SetStatusByHand(WorkStatus status, DateTimeOffset now)
    {
        bool isClosing = status.IsClosed();
        bool isNoLongerAwaited = Task.Status == WorkStatus.AwaitingDecision;
        Reviews.Work?.SetByHand(status, now);
        TransitionLog log = new(Task, now);
        log.Withdraw(Reviews.DecisionRequests.Where(decision => isClosing ? decision.IsOpen : isNoLongerAwaited && decision.IsWaiting).ToList());
        WorkStatus next = isClosing || !Reviews.IsWaitingForDecision ? status : WorkStatus.AwaitingDecision;
        log.MoveStatus(next);
        return log.ToTransition(Reviews) with { IsCalledOff = true };
    }

    /// <summary>
    ///     Puts the task back as it stood before <paramref name="change" />, opening again the Review rounds it ended and the Decision requests it
    ///     withdrew and letting the verdicts it left final be changed, at <paramref name="now" />; answers whether it did, which a change to those reviews since stops.
    /// </summary>
    public bool Undo(StatusChange change, DateTimeOffset now)
    {
        List<Deliverable> ended = (Reviews.Work?.Deliverables ?? []).Where(deliverable => deliverable.IsOver && change.EndedRoundIds.Contains(deliverable.CurrentRound.Id)).ToList();
        List<DecisionRequest> withdrawn = Reviews.DecisionRequests.Where(decision => decision.CurrentRound.EndedAt is not null && change.WithdrawnRequestIds.Contains(decision.Id)).ToList();
        bool isAskedSince = change.StatusBefore.IsClosed() && (Reviews.HasOpenDecision || Reviews.Work is { Deliverables: { } asked } && asked.Any(deliverable => !deliverable.IsOver));
        if (isAskedSince || ended.Count != change.EndedRoundIds.Length || withdrawn.Count != change.WithdrawnRequestIds.Length)
            return false;

        Reviews.Work?.UndoEnd(ended);
        Reviews.Work?.UndoFinality(change.FinalVerdictIds);
        UndoWithdraw(withdrawn);
        Task.UndoStatusChange(change);
        Reviews.NoteAwaitedOn(Task, now);
        Reviews.ForgetEndedStalls();
        return true;
    }

    /// <summary>Why a person may not set the task's status to <paramref name="to" /> by hand, or null when they may.</summary>
    public ReviewActionDenial? CheckManualStatus(WorkStatus to)
    {
        if (IsClosedByReview)
            return ReviewActionDenial.ClosedByReviewNotReopened;

        if (IsRejectionAnswer(to))
            return null;

        if (to.IsOnReviewPath())
            return ReviewActionDenial.StatusNotSetByHand;

        if (to == WorkStatus.Done && Reviews.IsHeldByDecision)
            return ReviewActionDenial.RequiredDecisionOpen;

        if (to == WorkStatus.Done && Reviews.Work is { HasOpenRejection: true })
            return ReviewActionDenial.RejectedWorkNotCompleted;

        bool isHeldOpen = Reviews.HasOpenWork || (to != WorkStatus.Done && Reviews.HasOpenDecision);
        return isHeldOpen ? ReviewActionDenial.ReviewOrDecisionOpen : null;
    }

    /// <summary>
    ///     Why a Rule may not set the task's status to <paramref name="to" />, or null when it may: what stops a person, an open Decision request, a deliverable that
    ///     waits on its reviewers, and an answer to a rejection.
    /// </summary>
    public ReviewActionDenial? CheckRuleStatus(WorkStatus to)
    {
        if (IsWaitedOn)
            return ReviewActionDenial.ReviewOrDecisionOpen;

        return IsRejectionAnswer(to) ? ReviewActionDenial.RejectedWorkNotCompleted : CheckManualStatus(to);
    }

    /// <summary>
    ///     Why a person may not set the task's status to <paramref name="to" /> together with others, or null when they may: what stops them for one task and, for Done, any open
    ///     Decision request and a deliverable that waits on its reviewers.
    /// </summary>
    public ReviewActionDenial? CheckSelectedStatus(WorkStatus to) =>
        to == WorkStatus.Done && IsWaitedOn ? ReviewActionDenial.ReviewOrDecisionOpen : CheckManualStatus(to);

    /// <summary>Whether <paramref name="to" /> is what the review panel offers after a rejection: rework as In progress, or closing as Rejected.</summary>
    private bool IsRejectionAnswer(WorkStatus to) =>
        (Task.Status == WorkStatus.ReviewRejected && to == WorkStatus.InProgress) || (to == WorkStatus.Rejected && Reviews.Work is { HasOpenRejection: true });

    /// <summary>Opens the withdrawn <paramref name="requests" /> again.</summary>
    private static void UndoWithdraw(IEnumerable<DecisionRequest> requests)
    {
        foreach (DecisionRequest decision in requests)
            decision.UndoWithdraw();
    }

    /// <summary>A transition that leaves the status of the task, whose reviews stand as <paramref name="state" /> says.</summary>
    private ReviewTransition Unchanged(TaskReviewState state, IReadOnlyList<ActivityChange> entries) =>
        new(Task.Status, Task.Status, entries, [], state);

    /// <summary>
    ///     Notes a Work review this change approved, or whose new round is approved as it is submitted, which may return the task along its
    ///     Request chain; while Expected deliverables are missing, that waits for them.
    /// </summary>
    private void NoteApproval(TaskReviewState state, TransitionLog log)
    {
        state.Work?.EndHoldWithout(ApprovedBefore);
        if (!state.IsWorkApproved)
            return;

        bool isJustApproved = log.IsNewRound || !IsApprovedBefore;
        bool isMissing = state.Missing.Any();
        if (isJustApproved && isMissing)
            state.Work!.HoldReturn(state.Return);
        else if (!isMissing && (isJustApproved || state.Work!.IsReturnHeld))
            state.Work!.Approve(state.Return, log.At);
    }

    private ReviewTransition FollowReviews(TaskReviewState state, TransitionLog log)
    {
        NoteApproval(state, log);
        return MoveToReviews(state, log);
    }

    /// <summary>Moves the task to the status <paramref name="state" /> gives it, withdrawing the open Decision requests when that closes it.</summary>
    private ReviewTransition MoveToReviews(TaskReviewState state, TransitionLog log)
    {
        log.MoveStatus(state.Status);
        if (Task.IsClosed)
            log.Withdraw(state.DecisionRequests.Where(decision => decision.IsOpen).ToList());

        return log.ToTransition(state);
    }

    private ReviewTransition FollowReviewsFrom(WorkStatus before, TransitionLog log)
    {
        NoteApproval(Reviews, log);
        if (Reviews.Status != before)
            return MoveToReviews(Reviews, log);

        if (Task.Status == WorkStatus.AwaitingDecision && !Reviews.IsWaitingForDecision)
            log.MoveStatus(Reviews.Status.IsClosed() ? WorkStatus.InProgress : Reviews.Status);

        return log.ToTransition(Reviews);
    }

    private readonly record struct TransitionLog(TaskItem Task, DateTimeOffset At, List<ActivityChange> Entries)
    {
        public List<DecisionRequest> Withdrawn { get; } = [];

        public bool IsNewRound { get; init; }

        private WorkStatus Previous { get; } = Task.Status;

        public TransitionLog(TaskItem task, DateTimeOffset at) : this(task, at, [])
        {
        }

        public void MoveStatus(WorkStatus status)
        {
            if (status != Task.Status)
                Entries.Add(new ActivityChange(ActivityKind.StatusChanged, Task.Status.ToString(), status.ToString()));

            DateMove droppedStart = Task.SetStatus(status, At);
            if (droppedStart.IsMoved)
                Entries.Add(ActivityChange.StartDateMoved(droppedStart));
        }

        public void Withdraw(IReadOnlyList<DecisionRequest> requests)
        {
            foreach (DecisionRequest decision in requests)
            {
                Entries.Add(new ActivityChange(ActivityKind.DecisionWithdrawn, To: decision.CurrentRound.Question));
                decision.Withdraw(At);
                Withdrawn.Add(decision);
            }
        }

        public ReviewTransition ToTransition(TaskReviewState state) => new(Previous, Task.Status, Entries, Withdrawn, state)
        {
            Return = state.Work?.ReturnedAt == At ? state.Return : null,
        };
    }
}
