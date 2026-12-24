using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Decisions;

[RemoteService]
public interface IDecisionRequestService
{
    /// <summary>
    ///     Asks a new Decision request of an open task, or the next round of one sent back, for whoever may change the task, who becomes
    ///     the round's Author; the decider is told.
    /// </summary>
    /// <exception cref="RefusedException">The task, the request, the answers or the decider do not allow it.</exception>
    Task AskAsync(DecisionRequestForm form, CancellationToken cancellationToken);

    /// <summary>Changes a request that waits for its decider, for whoever may change the task and is not its decider; a new decider is told.</summary>
    /// <exception cref="RefusedException">The task, the request, the caller, the answers or the decider do not allow the change.</exception>
    Task ChangeAsync(DecisionRequestForm form, CancellationToken cancellationToken);

    /// <summary>Records the caller's decision on a waiting request, telling the round's Author and the assignee.</summary>
    /// <exception cref="RefusedException">The caller is not the decider or may no longer decide on the task, the request no longer waits or has changed, or the words or the option are missing.</exception>
    Task DecideAsync(DecideForm form, CancellationToken cancellationToken);

    /// <summary>Withdraws an open request, for whoever may change the task; its rounds are kept.</summary>
    /// <exception cref="RefusedException">The task has no such request, or it is decided or withdrawn already.</exception>
    Task WithdrawAsync(WithdrawDecisionRequestForm form, CancellationToken cancellationToken);

    /// <summary>Routes an unrouted team Decision request to a teammate, for a lead or Dispatcher of that team or a team above it.</summary>
    Task RouteAsync(RouteDecisionForm form, CancellationToken cancellationToken);

    /// <summary>Teammates a lead or Dispatcher may route an unrouted team Decision request to.</summary>
    Task<IReadOnlyList<PersonSummary>> GetRouteCandidatesAsync(long taskId, long decisionRequestId, CancellationToken cancellationToken);
}
