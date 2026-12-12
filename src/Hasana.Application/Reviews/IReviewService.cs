using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Reviews;

[RemoteService]
public interface IReviewService
{
    /// <summary>Asks the named people for a Work review of a task, for whoever may change it, who becomes its Author; the task goes to In review.</summary>
    /// <exception cref="RefusedException">The task, the reviewers or the approval rule do not allow a review.</exception>
    Task RequestApprovalAsync(RequestApprovalForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the reviewers and the approval rule of an open task's review, for whoever may change the task and does not review it.
    ///     Reviewers added are asked at once unless the round is over; the Approve of one taken off no longer counts, an objection still does.
    /// </summary>
    /// <exception cref="RefusedException">The task, the caller, the reviewers or the approval rule do not allow the change.</exception>
    Task ChangeRequestAsync(RequestApprovalForm form, CancellationToken cancellationToken);

    /// <summary>Cancels the pending round of a review, for whoever may change the task, which goes back to In progress; its verdicts are kept.</summary>
    /// <exception cref="RefusedException">The task has no review, or its current round is decided or over.</exception>
    Task CancelRequestAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Starts the next round once the current one is decided or over, asking the same reviewers who may still review; the caller becomes its Author.</summary>
    /// <exception cref="RefusedException">The current round still waits, or the task or the caller do not allow another.</exception>
    Task ResubmitAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Gives the caller's verdict on a round, moving the task's status when the outcome changes and telling the assignee, or the Author while there is none.</summary>
    /// <exception cref="RefusedException">The caller is not a reviewer the round still hears, or the comment is missing.</exception>
    Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken);

    /// <summary>The people the caller may name to review a task, by name; none when they may not change it.</summary>
    Task<IReadOnlyList<PersonSummary>> GetCandidatesAsync(long taskId, CancellationToken cancellationToken);
}
