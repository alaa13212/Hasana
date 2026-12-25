using Hasana.Application.Agents;

namespace Hasana.Infrastructure.Agents;

/// <summary>Updates the tasks an agent names in a list, all or none.</summary>
internal interface IAgentTaskListUpdate
{
    /// <summary>
    ///     Changes each task of the <c>TaskIds</c> of <paramref name="update" /> as a Selection is changed. Refuses with every task in the way of any part of it, and with
    ///     <see cref="Application.Refusals.Refusal.AgentChangeForOneTaskOnly" /> what a Selection does not take.
    /// </summary>
    Task UpdateAsync(AgentTaskUpdate update, CancellationToken cancellationToken);
}
