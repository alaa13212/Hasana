namespace Hasana.Application.Agents;

/// <summary>The caller's connections, with the address they give a client to connect one more.</summary>
public sealed record OwnAgentConnections(string McpAddress, IReadOnlyList<AgentConnectionView> Connections);
