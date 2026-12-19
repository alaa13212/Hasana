using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>A task's reviews, the Work review and the Decision requests, with whether approval completes the task, and what they come to together.</summary>
public sealed record TaskReviewState(WorkReview? Work, IReadOnlyList<DecisionRequest> DecisionRequests, bool IsCompletedByApproval)
{
    /// <summary>Whether a decider's answer is waited for.</summary>
    public bool IsWaitingForDecision => DecisionRequests.Any(decision => decision.IsWaiting);

    /// <summary>Whether any deliverable sits with its reviewers, or a decider's answer is waited for, as <see cref="NoteAwaited" /> last noted the former.</summary>
    public bool IsWithReviewers => (Work?.Deliverables.Any(deliverable => deliverable.IsAwaited) ?? false) || IsWaitingForDecision;

    /// <summary>Whether an open required Decision request keeps the task from being completed.</summary>
    public bool IsHeldByDecision => DecisionRequests.Any(decision => decision.IsRequired && decision.IsOpen);

    /// <summary>Whether a Work review is standing and not approved, or a Decision request is open: the task's status then follows them.</summary>
    public bool HasOpenReviewOrDecision => Work is { IsStanding: true, Outcome: not ReviewOutcome.Approved } || DecisionRequests.Any(decision => decision.IsOpen);

    /// <summary>Whether the task waits on reviewers or a decider and nothing is back with the assignee, which pauses its Due date.</summary>
    public bool IsAwaited => Work is not { IsBackWithAssignee: true } && (Work is { IsWaiting: true } || IsWaitingForDecision);

    /// <summary>
    ///     The status the reviews give the task: that of a Work review that sent the work back, else Approved once the review approves (unless that approval returned the task along its Request chain) and
    ///     no required decision is open, else Awaiting decision while a decider is waited on, else that of the Work review, else In progress.
    /// </summary>
    public WorkStatus Status
    {
        get
        {
            WorkStatus? work = Work?.StatusWhen(IsCompletedByApproval);
            if (work is WorkStatus.ChangesRequested or WorkStatus.ReviewRejected)
                return work.Value;

            bool isApproved = work == WorkStatus.Approved && Work!.IsStanding;
            if (isApproved && !IsHeldByDecision)
                return WorkStatus.Approved;

            if (IsWaitingForDecision)
                return WorkStatus.AwaitingDecision;

            return work is null or WorkStatus.Approved ? WorkStatus.InProgress : work.Value;
        }
    }

    /// <summary>The hand-off the task returns along if the Work review is approved now; null when nobody handed it off.</summary>
    public ChainReturn? Return { get; init; }

    /// <summary>Whether the Work review stands approved.</summary>
    public bool IsWorkApproved => Work is { Outcome: ReviewOutcome.Approved, IsStanding: true };

    /// <summary>
    ///     The name of the one Review type that all a task in <paramref name="status" /> waits for was asked with, which shows in place of
    ///     In review or Awaiting decision; null otherwise.
    /// </summary>
    public string? PendingTypeName(WorkStatus status)
    {
        List<string> names = status switch
        {
            WorkStatus.InReview when Work is not null => Work.Deliverables.Where(deliverable => deliverable is { IsOptional: false, IsPending: true })
                .Select(deliverable => deliverable.TypeName).Distinct().ToList(),
            WorkStatus.AwaitingDecision => DecisionRequests.Where(decision => decision.IsWaiting).Select(decision => decision.TypeName).Distinct().ToList(),
            _ => [],
        };
        return names is [{ Length: > 0 } name] ? name : null;
    }

    /// <summary>Notes on every deliverable who is waited for.</summary>
    public void NoteAwaited()
    {
        foreach (Deliverable deliverable in Work?.Deliverables ?? [])
            deliverable.NoteAwaited();
    }

    /// <summary>Why a person may not move a task from <paramref name="from" /> to <paramref name="to" /> by hand, or null when they may.</summary>
    public ReviewActionDenial? CheckManualStatus(WorkStatus from, WorkStatus to) =>
        from == WorkStatus.Approved || (from == WorkStatus.Rejected && Work is { HasOpenRejection: true }) ? ReviewActionDenial.ClosedByReviewNotReopened :
        IsChoiceAfterRejection(from, to) ? null :
        !to.IsSetByHand() ? ReviewActionDenial.StatusSetByWorkflow :
        to == WorkStatus.Done && IsHeldByDecision ? ReviewActionDenial.RequiredDecisionOpen :
        to == WorkStatus.Done && Work is { HasOpenRejection: true } ? ReviewActionDenial.RejectedWorkNotCompleted :
        HasOpenReviewOrDecision ? ReviewActionDenial.StatusSetByReview :
        null;

    private bool IsChoiceAfterRejection(WorkStatus from, WorkStatus to) =>
        (from == WorkStatus.ReviewRejected && to == WorkStatus.InProgress) || (to == WorkStatus.Rejected && Work is { HasOpenRejection: true });
}
