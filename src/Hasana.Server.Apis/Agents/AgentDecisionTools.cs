using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Decisions;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentDecisionTools(IProjectDecisionsService decisions, IRecordedDecisionService recorded) : IAgentDecisionTools
{
    public Task<ProjectDecisions> ListDecisionsAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken) => decisions.GetAsync(query, cancellationToken);

    public async Task<CreatedItem> RecordDecisionAsync(RecordDecisionForm decision, CancellationToken cancellationToken) => new(await recorded.RecordAsync(decision, cancellationToken));
}
