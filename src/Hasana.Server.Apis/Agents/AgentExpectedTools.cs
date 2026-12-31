using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Reviews;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentExpectedTools(IAgentExpectedDeliverableActs acts, IExpectedDeliverableService expected, IReviewService reviews) : IAgentExpectedTools
{
    public async Task<AddedExpectedDeliverables> ChangeExpectedAsync(AgentExpectedChange change, CancellationToken cancellationToken) => new(await acts.ChangeAsync(change, cancellationToken));

    public Task HandOverAsync(AgentHandOver work, CancellationToken cancellationToken) => acts.HandOverAsync(work, cancellationToken);

    public Task RequestApprovalAsync(AgentApprovalRequest request, CancellationToken cancellationToken) => acts.RequestApprovalAsync(request, cancellationToken);

    public Task CancelApprovalRequestAsync(long taskId, CancellationToken cancellationToken) => reviews.CancelRequestAsync(taskId, cancellationToken);

    public Task TakeBackAsync(long taskId, long expectedId, CancellationToken cancellationToken) => acts.TakeBackAsync(new ExpectedDeliverableKey(taskId, expectedId), cancellationToken);

    public Task MarkNotNeededAsync(long taskId, long expectedId, string reason, CancellationToken cancellationToken) =>
        expected.MarkNotNeededAsync(new NotNeededForm { Expected = new ExpectedDeliverableKey(taskId, expectedId), Reason = reason }, cancellationToken);

    public Task PutBackAsync(long taskId, long expectedId, CancellationToken cancellationToken) => expected.PutBackAsync(new ExpectedDeliverableKey(taskId, expectedId), cancellationToken);
}
