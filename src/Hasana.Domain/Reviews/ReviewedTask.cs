using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>Applies review and decision changes to a task and computes the resulting status transition, activity entries and withdrawals.</summary>
public readonly record struct ReviewedTask(TaskItem Task, TaskReviewState Reviews)
{
    /// <summary>Applies a newly requested Work review and moves the task to the status the reviews come to.</summary>
    public ReviewTransition RequestWork(WorkReview added, DateTimeOffset now) =>
        FollowReviews(Reviews with { Work = added }, new TransitionLog(now));

    /// <summary>Applies <paramref name="change" /> to the task's Work review and follows the resulting review status when any round stands.</summary>
    public ReviewTransition ChangeWork(Action change, DateTimeOffset now)
    {
        WorkStatus before = Reviews.Status;
        List<Deliverable> waited = Reviews.Work!.Deliverables.Where(deliverable => deliverable is { IsOptional: false, IsPending: true }).ToList();
        change();
        TransitionLog log = new(now, [new(ActivityKind.ReviewChanged)]);
        List<Deliverable> kept = Reviews.Work.Deliverables;
        ReviewTransition transition = kept.Any(deliverable => !deliverable.IsOver)
            ? FollowReviewsFrom(before, log)
            : log.ToTransition(Task.Status, Task.Status) with { IsAwaited = Reviews.IsAwaited };
        return transition with { IsCalledOff = waited.Any(deliverable => deliverable.IsOptional || !kept.Contains(deliverable)) };
    }

    /// <summary>Cancels the pending Work review and moves the task back when it was waiting on the review.</summary>
    public ReviewTransition CancelWork(DateTimeOffset now)
    {
        WorkReview review = Reviews.Work!;
        bool didWait = review.IsWaiting;
        review.Cancel(now);
        TransitionLog log = new(now, [new(ActivityKind.ReviewCancelled)]);
        ReviewTransition transition = didWait && review.IsWithdrawn ? FollowReviews(Reviews, log) : log.ToTransition(Task.Status, Task.Status) with { IsAwaited = Reviews.IsAwaited };
        return transition with { IsCalledOff = true };
    }

    /// <summary>Submits the next round of a deliverable and updates the task's status when it is not optional.</summary>
    public ReviewTransition Resubmit(Resubmission resubmission)
    {
        WorkReview review = Reviews.Work!;
        review.Change(resubmission.Deliverable, resubmission.Terms);
        review.Submit(resubmission.Deliverable, resubmission.Start);
        if (!resubmission.Deliverable.IsOptional)
            return FollowReviews(Reviews, new TransitionLog(resubmission.Start.At));

        return Unchanged(Reviews, []);
    }

    /// <summary>Records a reviewer's verdict on a deliverable and follows any resulting change in review status.</summary>
    public ReviewTransition GiveVerdict(Deliverable deliverable, ReviewVerdict verdict)
    {
        WorkStatus before = Reviews.Status;
        Reviews.Work!.Answer(deliverable, verdict);
        return FollowReviewsFrom(before, new TransitionLog(verdict.At));
    }

    /// <summary>Records an attachment change on a deliverable's current round and follows any resulting change in review status.</summary>
    public ReviewTransition ChangeRoundAttachments(Deliverable deliverable, RoundAttachmentChange change)
    {
        WorkStatus before = Reviews.Status;
        Reviews.Work!.ChangeAttachments(deliverable);
        return FollowReviewsFrom(before, new TransitionLog(change.At, [change.Entry]));
    }

    /// <summary>Routes an unrouted team deliverable to a teammate and records the activity entry.</summary>
    public ReviewTransition RouteWork(Deliverable deliverable, ReviewRouting routing)
    {
        Reviews.Work!.Route(deliverable, routing.TargetId);
        return Unchanged(Reviews, [new(ActivityKind.ReviewRouted, From: routing.TeamName, To: deliverable.Name, TargetId: routing.TargetId)]);
    }

    /// <summary>Removes a declining reviewer from a deliverable and follows any resulting change in review status.</summary>
    public ReviewTransition DeclineWork(Deliverable deliverable, ReviewDeclining declining)
    {
        WorkStatus before = Reviews.Status;
        Reviews.Work!.Decline(deliverable, declining.PersonId);
        return FollowReviewsFrom(before, new TransitionLog(declining.At, [new(ActivityKind.ReviewDeclined, From: deliverable.Name, To: declining.Comment)]));
    }

    /// <summary>Hands a deliverable review from one teammate to another and records the activity entry.</summary>
    public ReviewTransition HandWork(Deliverable deliverable, ReviewHandOff handOff)
    {
        Reviews.Work!.Hand(deliverable, handOff);
        return Unchanged(Reviews, [new(ActivityKind.ReviewHanded, To: deliverable.Name, TargetId: handOff.ToPersonId)]);
    }

    /// <summary>Routes an unrouted team Decision request to a teammate and records the activity entry.</summary>
    public ReviewTransition RouteDecision(DecisionRequest request, ReviewRouting routing)
    {
        request.Route(routing.TargetId);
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

        WorkStatus previous = Task.Status;
        TransitionLog log = new(asking.Start.At);
        log.MoveStatus(Task, WorkStatus.AwaitingDecision);
        return log.ToTransition(previous, Task.Status) with { IsAwaited = asked.IsAwaited };
    }

    /// <summary>Changes an open Decision request and follows any resulting change in review status.</summary>
    public ReviewTransition ChangeDecisionRequest(DecisionRequest request, DecisionChange change)
    {
        WorkStatus before = Reviews.Status;
        request.SetRequired(change.IsRequired);
        request.Change(change.Terms);
        return FollowReviewsFrom(before, new TransitionLog(change.At, [new(ActivityKind.DecisionChanged, To: change.Terms.Question)]));
    }

    /// <summary>Records a decider's answer and follows any resulting change in review status.</summary>
    public ReviewTransition Decide(DecisionRequest request, DecisionTaking taking)
    {
        WorkStatus before = Reviews.Status;
        request.Decide(taking.Attempt, taking.At);
        return FollowReviewsFrom(before, new TransitionLog(taking.At));
    }

    /// <summary>Withdraws an open Decision request and follows any resulting change in review status.</summary>
    public ReviewTransition WithdrawDecisionRequest(DecisionRequest request, DateTimeOffset now)
    {
        WorkStatus before = Reviews.Status;
        TransitionLog log = new(now);
        log.Withdraw([request]);
        return FollowReviewsFrom(before, log) with { IsCalledOff = true };
    }

    /// <summary>Moves the task to a status set by hand, ending Work review rounds and withdrawing Decision requests as required.</summary>
    public ReviewTransition SetStatusByHand(WorkStatus status, DateTimeOffset now)
    {
        WorkStatus previous = Task.Status;
        bool isClosing = status.IsClosed();
        bool isNoLongerAwaited = Task.Status == WorkStatus.AwaitingDecision;
        Reviews.Work?.SetByHand(status, now);
        TransitionLog log = new(now);
        log.Withdraw(Reviews.DecisionRequests.Where(decision => isClosing ? decision.IsOpen : isNoLongerAwaited && decision.IsWaiting).ToList());
        WorkStatus next = isClosing || !Reviews.IsWaitingForDecision ? status : WorkStatus.AwaitingDecision;
        log.MoveStatus(Task, next);
        return log.ToTransition(previous, Task.Status) with { IsAwaited = Reviews.IsAwaited, IsCalledOff = true };
    }

    /// <summary>A transition that leaves the status of the task, whose reviews stand as <paramref name="state" /> says.</summary>
    private ReviewTransition Unchanged(TaskReviewState state, IReadOnlyList<ActivityChange> entries) =>
        new(Task.Status, Task.Status, entries, []) { IsAwaited = state.IsAwaited };

    private ReviewTransition FollowReviews(TaskReviewState state, TransitionLog log)
    {
        WorkStatus previous = Task.Status;
        log.MoveStatus(Task, state.Status);
        if (Task.IsClosed)
            log.Withdraw(state.DecisionRequests.Where(decision => decision.IsOpen).ToList());

        return log.ToTransition(previous, Task.Status) with { IsAwaited = state.IsAwaited };
    }

    private ReviewTransition FollowReviewsFrom(WorkStatus before, TransitionLog log)
    {
        if (Reviews.Status != before)
            return FollowReviews(Reviews, log);

        WorkStatus previous = Task.Status;
        if (Task.Status == WorkStatus.AwaitingDecision && !Reviews.IsWaitingForDecision)
            log.MoveStatus(Task, Reviews.Status.IsClosed() ? WorkStatus.InProgress : Reviews.Status);

        return log.ToTransition(previous, Task.Status) with { IsAwaited = Reviews.IsAwaited };
    }

    private readonly record struct TransitionLog(DateTimeOffset At, List<ActivityChange> Entries, List<DecisionRequest> Withdrawn)
    {
        public TransitionLog(DateTimeOffset at) : this(at, [], [])
        {
        }

        public TransitionLog(DateTimeOffset at, List<ActivityChange> entries) : this(at, entries, [])
        {
        }

        public void MoveStatus(TaskItem task, WorkStatus status)
        {
            if (status != task.Status)
                Entries.Add(new ActivityChange(ActivityKind.StatusChanged, task.Status.ToString(), status.ToString()));

            task.SetStatus(status, At);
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

        public ReviewTransition ToTransition(WorkStatus previous, WorkStatus status) => new(previous, status, Entries, Withdrawn);
    }
}
