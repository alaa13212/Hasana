using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentRuleTools(IAgentRuleReader reader) : IAgentRuleTools
{
    public Task<AgentRules> ListRulesAsync(CancellationToken cancellationToken, long? projectId, long? teamId) => reader.ListRulesAsync(projectId, teamId, cancellationToken);

    public Task<AgentPage<AgentRuleRun>> ListRuleRunsAsync(long ruleId, CancellationToken cancellationToken, string? cursor) => reader.ListRunsAsync(ruleId, cursor, cancellationToken);
}
