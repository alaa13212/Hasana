namespace Hasana.Application.Agents;

/// <summary>Every connection in the workspace and every blocked client.</summary>
public sealed record AllAgentConnections(IReadOnlyList<AgentConnectionView> Connections, IReadOnlyList<BlockedAgentClient> Blocked);
