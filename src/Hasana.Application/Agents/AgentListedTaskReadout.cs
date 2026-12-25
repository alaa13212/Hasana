using Hasana.Application.Appreciations;

namespace Hasana.Application.Agents;

/// <summary>What is read beside a task to list it for an agent: where the list shows it, and its Appreciations in the order they were given.</summary>
public sealed record AgentListedTaskReadout(AgentTaskPlaceReadout Place, IEnumerable<GivenAppreciation> Appreciations);
