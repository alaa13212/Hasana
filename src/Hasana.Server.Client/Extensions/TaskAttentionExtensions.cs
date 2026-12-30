using Hasana.Application.Decisions;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Extensions;

/// <summary>What a task waits for the person looking at it to do.</summary>
public static class TaskAttentionExtensions
{
    /// <summary>
    ///     Whether the next step on the open task is that of the person <paramref name="personId" />, who looks at it: something of it waits for them, or
    ///     it is assigned to them and waits on nobody else.
    /// </summary>
    public static bool IsMoveOf(this TaskDetail task, long? personId) =>
        !task.Status.IsClosed()
        && (task.IsTriageAwaited() || task.IsReviewAwaited() || task.IsDecisionAwaited()
            || (task.Assignee?.Id == personId && personId is not null && !task.IsWaitingOnReview() && !(task.Status == WorkStatus.ToDo && task.Dependencies.OpenBlockingCount > 0)));

    /// <summary>Whether the task stands still until a review or a decision on it is given.</summary>
    public static bool IsWaitingOnReview(this TaskDetail task) =>
        task.Pause is not null || task.Status is WorkStatus.InReview or WorkStatus.AwaitingDecision;

    /// <summary>Whether the task sits in an Intake the person may triage or claim from.</summary>
    public static bool IsTriageAwaited(this TaskDetail task) => task.Triage.CanTriage || task.Triage.CanClaim;

    /// <summary>Whether the task's review waits for the person's verdict, routing or resubmission, for them to ask somebody in place of a deactivated reviewer, or for their choice after a rejection.</summary>
    public static bool IsReviewAwaited(this TaskDetail task) =>
        task.Review is { } review
        && (task is { Status: WorkStatus.ReviewRejected, CanEdit: true } || review.Deliverables.Any(deliverable => deliverable.CanAnswer || deliverable.CanRoute || deliverable.CanResubmit || (deliverable.IsStalled && review.CanChange)));

    /// <summary>Whether a Decision request of the task waits for the person to decide, route, ask again or ask somebody else.</summary>
    public static bool IsDecisionAwaited(this TaskDetail task) =>
        (task.DecisionRequests ?? []).Any(IsAwaited);

    /// <summary>Whether the open <paramref name="decision" /> waits for the person to decide, route, ask again or ask somebody else.</summary>
    public static bool IsAwaited(this DecisionRequestView decision) =>
        decision.IsOpen && (decision.CanAnswer || decision.CanRoute || decision.CanAskAgain || decision is { IsStalled: true, CanChange: true });
}
