using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Decisions;
using Hasana.Application.Reviews;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentReviewTools(IReviewService reviews, IDecisionRequestService decisions) : IAgentReviewTools
{
    public Task GiveVerdictAsync(AgentVerdictAnswer verdict, CancellationToken cancellationToken) => reviews.GiveVerdictAsync(verdict.ToForm(), cancellationToken);

    public Task AnswerDecisionAsync(AgentDecisionAnswer decision, CancellationToken cancellationToken) => decisions.DecideAsync(decision.ToForm(), cancellationToken);
}
