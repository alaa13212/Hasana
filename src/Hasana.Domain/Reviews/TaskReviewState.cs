using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>A task's reviews, the Work review and the Decision requests, with whether approval completes the task, and what they come to together.</summary>
public sealed record TaskReviewState(WorkReview? Work, IReadOnlyList<DecisionRequest> DecisionRequests, bool IsCompletedByApproval)
{
    /// <summary>Whether a decider's answer is waited for.</summary>
    public bool IsWaitingForDecision => DecisionRequests.Any(decision => decision.IsWaiting);

    /// <summary>Whether an open required Decision request keeps the task from being completed.</summary>
    public bool IsHeldByDecision => DecisionRequests.Any(decision => decision.IsRequired && decision.IsOpen);

    /// <summary>Whether the task waits on reviewers or a decider and nothing is back with the assignee, which pauses its Due date.</summary>
    public bool IsAwaited => Work is not { IsBackWithAssignee: true } && (Work is { IsWaiting: true } || IsWaitingForDecision);

    /// <summary>
    ///     The status the reviews give the task: that of a Work review that sent the work back, else Approved once the review approves and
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

    /// <summary>Why a person may not set <paramref name="status" /> by hand, or null when they may.</summary>
    public ReviewActionDenial? CheckManualStatus(WorkStatus status) =>
        Work is not null && status.IsSetByReview() ? ReviewActionDenial.StatusSetByReview :
        status is WorkStatus.Done or WorkStatus.Approved && IsHeldByDecision ? ReviewActionDenial.RequiredDecisionOpen :
        status == WorkStatus.Done && Work is { HasOpenRejection: true } ? ReviewActionDenial.RejectedWorkNotCompleted :
        null;
}
