namespace Hasana.Application.Agents;

/// <summary>The caller's connections, with the address they give a client to connect one more.</summary>
public sealed record OwnAgentConnections(string McpAddress, IReadOnlyList<AgentConnectionView> Connections)
{
    /// <summary>The connections without the one that has <paramref name="connectionId" />.</summary>
    public OwnAgentConnections Without(long connectionId) => this with { Connections = Connections.Where(connection => connection.Id != connectionId).ToList() };
}
