using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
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
        && ((task.IsWaitingOnRequester ? task.Requester?.Id == personId : task.IsTriageAwaited()) || task.IsReviewAwaited(personId) || task.IsDecisionAwaited(personId)
            || (task.Assignee?.Id == personId && personId is not null && !task.IsWaitingOnReview() && !(task.Status == WorkStatus.ToDo && task.Dependencies.OpenBlockingCount > 0)));

    /// <summary>Who else has the next step on the open task, by name: the Requester who was asked, whoever reworks what was sent back or asks another reviewer, else the assignee or their team; null for nobody, or while reviewers or a decider have it.</summary>
    public static string? MoverOf(this TaskDetail task)
    {
        if (task.Status.IsClosed())
            return null;

        if (task.IsWaitingOnRequester)
            return task.Requester?.Name;

        IReadOnlyList<DeliverableView> deliverables = task.Review?.Deliverables ?? [];
        if (deliverables.FirstOrDefault(deliverable => deliverable.IsLackingReviewer()) is { } lacking)
            return task.ReviewerAskerOf(lacking)?.Name;

        if (task.IsWaitingOnReview())
            return null;

        return task.Assignee?.Name
               ?? (task.Status is WorkStatus.ChangesRequested or WorkStatus.ReviewRejected && deliverables.FirstOrDefault(IsSentBack) is { } returned ? task.ReworkerOf(returned).Name : null)
               ?? task.AssigneeTeam?.Name;
    }

    /// <summary>Whether the task stands still until a review or a decision on it is given.</summary>
    public static bool IsWaitingOnReview(this TaskDetail task) =>
        task.Pause is not null || task.Status is WorkStatus.InReview or WorkStatus.AwaitingDecision;

    /// <summary>Whether the task sits in an Intake the person may triage or claim from.</summary>
    public static bool IsTriageAwaited(this TaskDetail task) => task.Triage.CanTriage || task.Triage.CanClaim;

    /// <summary>
    ///     Whether the task's review waits for the person <paramref name="personId" />: for their verdict or routing, for them to rework or submit again what is
    ///     theirs, or to ask somebody in place of a reviewer who is deactivated or now the assignee, or of those who declined.
    /// </summary>
    public static bool IsReviewAwaited(this TaskDetail task, long? personId) =>
        task.Review is { } review
        && (review.Deliverables.Any(deliverable => (deliverable.CanAnswer && deliverable.IsAnswerNeededFrom(personId))
                                                   || deliverable.CanRoute
                                                   || (deliverable.CanResubmit && deliverable.IsSentBack() && task.ReworkerOf(deliverable).Id == personId)
                                                   || (review.CanChange && deliverable.IsStallMoveOf(personId))
                                                   || (deliverable.IsLackingReviewer() && review.CanChange && task.ReviewerAskerOf(deliverable)?.Id == personId))
            || (task is { Status: WorkStatus.ReviewRejected, CanEdit: true } && review.Deliverables.Any(deliverable => deliverable.IsSentBack() && task.ReworkerOf(deliverable).Id == personId)));

    /// <summary>Whether the person may give a verdict on the task's review or route it.</summary>
    public static bool IsVerdictOffered(this TaskDetail task) => task.Review is { } review && review.Deliverables.Any(IsAnswerOffered);

    /// <summary>Whether the person may give a verdict on <paramref name="deliverable" /> or route it.</summary>
    public static bool IsAnswerOffered(this DeliverableView deliverable) => deliverable.CanAnswer || deliverable.CanRoute;

    /// <summary>Whether a Decision request of the task waits for the person <paramref name="personId" /> to decide, route, ask again or ask somebody else.</summary>
    public static bool IsDecisionAwaited(this TaskDetail task, long? personId) =>
        (task.DecisionRequests ?? []).Any(decision => decision.IsAwaited(personId));

    /// <summary>Whether the open <paramref name="decision" /> waits for the person <paramref name="personId" /> to decide, route, ask again or ask somebody else.</summary>
    public static bool IsAwaited(this DecisionRequestView decision, long? personId) =>
        decision.IsAnswerOffered() || (decision is { IsOpen: true, CanChange: true } && decision.IsStallMoveOf(personId));

    /// <summary>Whether the person may decide, route or ask again on an open Decision request of the task.</summary>
    public static bool IsAnswerOffered(this TaskDetail task) => (task.DecisionRequests ?? []).Any(IsAnswerOffered);

    /// <summary>Whether leads have to ask somebody else for something stalled of the task, in place of its deactivated Author.</summary>
    public static bool IsLeftToLeads(this TaskDetail task) =>
        (task.Review?.Deliverables ?? []).Any(deliverable => deliverable is { IsStalled: true, StallLeads.Count: > 0 })
        || (task.DecisionRequests ?? []).Any(decision => decision is { IsStalled: true, StallLeads.Count: > 0 });

    /// <summary>Whether the deliverable, which the review needs, stands still until its Author asks someone.</summary>
    private static bool IsLackingReviewer(this DeliverableView deliverable) => deliverable is { IsUnasked: true, IsOptional: false };

    private static bool IsAnswerOffered(this DecisionRequestView decision) => decision.IsOpen && (decision.CanAnswer || decision.CanRoute || decision.CanAskAgain);

    private static bool IsAnswerNeededFrom(this DeliverableView deliverable, long? personId) =>
        deliverable.Outcome == ReviewOutcome.Pending && deliverable.WaitingOn.Any(person => person.Id == personId);

    private static bool IsSentBack(this DeliverableView deliverable) => deliverable.Outcome is ReviewOutcome.ChangesRequested or ReviewOutcome.Rejected;

    /// <summary>Who works on what a review of <paramref name="deliverable" /> sent back: the assignee, else its Author.</summary>
    private static PersonSummary ReworkerOf(this TaskDetail task, DeliverableView deliverable) => task.Assignee ?? deliverable.Rounds[^1].Author;

    /// <summary>Who asks someone to review <paramref name="deliverable" />, which nobody is asked to: its Author, or the assignee in place of a deactivated one.</summary>
    private static PersonSummary? ReviewerAskerOf(this TaskDetail task, DeliverableView deliverable) => deliverable.IsAuthorDeactivated ? task.Assignee : deliverable.Rounds[^1].Author;
}
