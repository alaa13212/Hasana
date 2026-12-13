namespace Hasana.Application.Agents;

/// <summary>Every connection in the workspace, the clients that had one before and are not blocked, and every blocked client.</summary>
public sealed record AllAgentConnections(
    IReadOnlyList<AgentConnectionView> Connections,
    IReadOnlyList<AgentClientView> Former,
    IReadOnlyList<AgentClientView> Blocked);
