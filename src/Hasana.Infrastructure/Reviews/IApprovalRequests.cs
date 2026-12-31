using Hasana.Application.Refusals;
using Hasana.Application.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Asks for approval by what GitHub said before the task was held.</summary>
internal interface IApprovalRequests
{
    /// <summary>
    ///     What GitHub says now of the pull requests <paramref name="asks" /> link or ask about again, read without holding the task and only once nothing else refuses an ask with one;
    ///     none when they name none. Call it outside a change.
    /// </summary>
    Task<PullRequestReads> ReadPullRequestsAsync(ApprovalAsks asks, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="IReviewService.RequestApprovalAsync" /> for deliverables without a Review type, checked on the task as it stands and linked by what <paramref name="answers" /> tell;
    ///     refuses with <see cref="Refusal.UnknownPullRequest" /> for one they tell nothing of.
    /// </summary>
    Task RequestApprovalAsync(RequestApprovalForm form, PullRequestReads answers, CancellationToken cancellationToken);

    /// <summary>As <see cref="IReviewService.ResubmitAsync" />, checked on the task as it stands and decided by what <paramref name="answers" /> tell.</summary>
    Task ResubmitAsync(ResubmitForm form, PullRequestReads answers, CancellationToken cancellationToken);
}
