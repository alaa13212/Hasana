namespace Hasana.Application.Agents;

/// <summary>A new name an agent gives a section of a project.</summary>
public sealed record AgentSectionRename(long SectionId, string Name);
