using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Goals;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentGoalTools(IGoalService goals, IAgentGoalReader reader) : IAgentGoalTools
{
    public Task<GoalList> ListGoalsAsync(GoalsQuery query, CancellationToken cancellationToken) => goals.GetGoalsAsync(query, cancellationToken);

    public Task<AgentGoalDetail> GetGoalAsync(long goalId, CancellationToken cancellationToken, long? statusUpdateId) => reader.GetGoalAsync(goalId, statusUpdateId, cancellationToken);
}
