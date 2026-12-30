using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Extensions;

/// <summary>Why a task is not completed, or reopened, by hand, as keys of the words that say so.</summary>
public static class CompletionReasons
{
    private const string LEFT_TO_DECISION = "CheckLeftToDecision";

    /// <summary>What keeps the review path of a task in <paramref name="status" />, which has a Work review when <paramref name="isReviewed" />, from being left by hand; null for nothing.</summary>
    public static string? KeyOf(WorkStatus status, bool isReviewed) => status switch
    {
        WorkStatus.Approved or WorkStatus.Rejected => "CheckClosedByReview",
        _ when isReviewed => "CheckLeftToReview",
        WorkStatus.AwaitingDecision => LEFT_TO_DECISION,
        _ when status.IsOnReviewPath() => "CheckLeftToReview",
        _ => null,
    };

    /// <summary>What keeps whoever may change the open <paramref name="task" /> from completing it; null for nothing.</summary>
    public static string? KeyOf(TaskDetail task) => task switch
    {
        { CanEdit: false } or { CompletionRefusal: null } => null,
        _ when task.Status.IsClosed() => null,
        { CompletionRefusal: Refusal.RequiredDecisionOpen } => LEFT_TO_DECISION,
        _ => KeyOf(task.Status, task.Review is not null) ?? LEFT_TO_DECISION,
    };
}
