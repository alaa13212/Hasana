using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>The goals an agent reads, as its person may; on the server only.</summary>
public interface IAgentGoalReader
{
    /// <summary>
    ///     A goal with its progress, connections and Status updates, and the one with <paramref name="statusUpdateId" /> in full if named; refuses with
    ///     <see cref="Refusal.UnknownGoal" /> unless the person may read it, and with <see cref="Refusal.UnknownStatusUpdate" /> when the named update is not one of the goal's.
    /// </summary>
    Task<AgentGoalDetail> GetGoalAsync(long goalId, long? statusUpdateId, CancellationToken cancellationToken);
}
