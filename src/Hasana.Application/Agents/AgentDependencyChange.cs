namespace Hasana.Application.Agents;

/// <summary>What an agent changing the dependencies of a task asks: the links to take away, done first, and those to add or to change the type of.</summary>
public sealed record AgentDependencyChange(long TaskId, IReadOnlyList<AgentDependencyLink>? Add = null, IReadOnlyList<AgentDependencyLink>? Remove = null);
