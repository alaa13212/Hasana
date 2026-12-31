using Hasana.Application.Refusals;
using Hasana.Application.Reviews;

namespace Hasana.Application.Agents;

/// <summary>What an agent does with the Expected deliverables of a task as its person could; on the server only.</summary>
/// <remarks>Refuses a call with a list longer than its limit, before anything is held or changed, with <see cref="AgentListTooLongException" />.</remarks>
public interface IAgentExpectedDeliverableActs
{
    /// <summary>What the person picks from for the list, and whom they may ask for an approval; refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<AgentExpectedOptions> GetOptionsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Adds and changes items and takes others off the list as one change, as <see cref="IExpectedDeliverableService.SaveAsync" /> and <see cref="IExpectedDeliverableService.RemoveAsync" /> do, all or none; answers the ids of those added, in the order sent.</summary>
    Task<IReadOnlyList<long>> ChangeAsync(AgentExpectedChange change, CancellationToken cancellationToken);

    /// <summary>Hands one over as <see cref="IExpectedDeliverableService.HandOverAsync" /> does, attaching the link or file to the task first; refuses with <see cref="Refusal.AgentHandOverUnclear" />.</summary>
    Task HandOverAsync(AgentHandOver work, CancellationToken cancellationToken);

    /// <summary>Takes one back as <see cref="IExpectedDeliverableService.TakeBackAsync" /> does; refuses one that is not handed over, with <see cref="Refusal.ExpectedDeliverableInReview" />, <see cref="Refusal.ExpectedDeliverableNotNeeded" /> or <see cref="Refusal.ExpectedDeliverableNotHandedOver" />.</summary>
    Task TakeBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken);

    /// <summary>
    ///     Asks for the approval of those named, all or none: as <see cref="IReviewService.ResubmitAsync" /> does for one sent back that names nobody new, whose approver was asked and whose reviewers the caller is none of, else as
    ///     <see cref="IReviewService.RequestApprovalAsync" /> does, of whoever would approve it now when it names nobody; refuses with <see cref="ApproverNeededException" /> when that cannot be worked out.
    /// </summary>
    Task RequestApprovalAsync(AgentApprovalRequest request, CancellationToken cancellationToken);
}
