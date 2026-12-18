namespace Hasana.Application.Agents;

/// <summary>What an agent creating subtasks asks: the names in the order sent, and where they go among the others, last by default.</summary>
public sealed record NewAgentSubtasks(long ParentId, IReadOnlyList<string> Names, long? SectionId = null, AgentPlace? Place = null);
