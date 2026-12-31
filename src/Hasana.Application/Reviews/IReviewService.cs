using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Reviews;

[RemoteService]
public interface IReviewService
{
    /// <summary>Asks for a Work review of a task, for whoever may change it, who becomes its Author; the project's required reviewers are added. On a task with Expected deliverables the request joins the review the task has, and each deliverable that names one takes its name and kind. With a Review type, asks its deliverable instead, adding it to the review the task has.</summary>
    /// <exception cref="RefusedException">The task, the deliverables, the reviewers or an approval rule do not allow a review, or GitHub or a limit on reading it does not allow a pull request.</exception>
    Task RequestApprovalAsync(RequestApprovalForm form, CancellationToken cancellationToken);

    /// <summary>Changes the deliverables, reviewers and approval rules of an open task's review, for whoever may change the task and does not review it.</summary>
    /// <exception cref="RefusedException">The task, the caller, the deliverables, the reviewers or an approval rule do not allow the change, or GitHub or a limit on reading it does not allow a pull request.</exception>
    Task ChangeRequestAsync(RequestApprovalForm form, CancellationToken cancellationToken);

    /// <summary>Cancels the pending rounds of a review, for whoever may change the task, which goes back to In progress when it waited on them; verdicts are kept.</summary>
    /// <exception cref="RefusedException">The task has no review, or no round of it is pending.</exception>
    Task CancelRequestAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Starts the next round of a decided or withdrawn deliverable, asking its reviewers who may still review, the Required reviewers or their stand-ins, and the team that has not routed it; the caller becomes its Author.</summary>
    /// <exception cref="RefusedException">The current round still waits, the task or the caller do not allow another, a reviewer was asked through a team that is retired, or the caller had GitHub read too many pull requests.</exception>
    Task ResubmitAsync(ResubmitForm form, CancellationToken cancellationToken);

    /// <summary>Gives the caller's verdict on a round of a deliverable, or another in place of the one they gave on it, telling the assignee, or the round's Author while there is none, those its words mention, the Requester of a rejection and, of a change, everyone told of the verdicts it takes the place of.</summary>
    /// <exception cref="RefusedException">The caller is not a reviewer the round still hears or may no longer review the task, the comment is missing, or, for a change, they gave none, gave the same, or another round, a status set by hand, the next copy of a repeating task or the task's return made it too late.</exception>
    Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken);

    /// <summary>Routes an unrouted team deliverable to a teammate, for a lead or Dispatcher of that team or a team above it.</summary>
    Task RouteDeliverableAsync(RouteDeliverableForm form, CancellationToken cancellationToken);

    /// <summary>Hands the caller's review of a deliverable to an eligible teammate, telling the new reviewer and the Author.</summary>
    Task HandAsync(HandReviewForm form, CancellationToken cancellationToken);

    /// <summary>Declines to review a deliverable with a reason, removing the caller and telling the Author.</summary>
    Task DeclineAsync(DeclineReviewForm form, CancellationToken cancellationToken);

    /// <summary>Who the caller may name to review or decide on a task, by name, who its project requires, which approvers of its Expected deliverables may be asked, whom they most likely ask, and the teams they may route through.</summary>
    Task<ReviewRequestOptions> GetRequestOptionsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Teammates a lead or Dispatcher may route an unrouted team deliverable to.</summary>
    Task<IReadOnlyList<PersonSummary>> GetRouteCandidatesAsync(long taskId, long deliverableId, CancellationToken cancellationToken);

    /// <summary>Teammates the caller may hand their deliverable review to.</summary>
    Task<IReadOnlyList<PersonSummary>> GetHandCandidatesAsync(long taskId, long deliverableId, CancellationToken cancellationToken);
}
