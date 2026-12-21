using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Extensions;

/// <summary>What a task waits for the person looking at it to do.</summary>
public static class TaskAttentionExtensions
{
    /// <summary>Whether the task sits in an Intake the person may triage or claim from.</summary>
    public static bool IsTriageAwaited(this TaskDetail task) => task.Triage.CanTriage || task.Triage.CanClaim;

    /// <summary>Whether the task's review waits for the person's verdict, routing or resubmission, or for their choice after a rejection.</summary>
    public static bool IsReviewAwaited(this TaskDetail task) =>
        task.Review is { } review
        && (task is { Status: WorkStatus.ReviewRejected, CanEdit: true } || review.Deliverables.Any(deliverable => deliverable.CanAnswer || deliverable.CanRoute || deliverable.CanResubmit));

    /// <summary>Whether a Decision request of the task waits for the person to decide, route or ask again.</summary>
    public static bool IsDecisionAwaited(this TaskDetail task) =>
        (task.DecisionRequests ?? []).Any(decision => decision.IsOpen && (decision.CanAnswer || decision.CanRoute || decision.CanAskAgain));
}
