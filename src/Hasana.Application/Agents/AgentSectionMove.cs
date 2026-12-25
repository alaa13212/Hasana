namespace Hasana.Application.Agents;

/// <summary>A section of a project an agent moves to a place among the others, last with no place.</summary>
public sealed record AgentSectionMove(long SectionId, AgentSectionPlace? Place = null);
