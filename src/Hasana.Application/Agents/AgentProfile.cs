namespace Hasana.Application.Agents;

/// <summary>Who an agent acts as.</summary>
public sealed record AgentProfile(long Id, string Name, string Email, string Organisation, bool IsWorkspaceAdmin, IReadOnlyList<AgentProfileTeam> Teams);
