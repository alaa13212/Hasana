namespace Hasana.Application.Agents;

/// <summary>Every connection in the workspace, the clients that had one before and are not blocked, and every blocked client.</summary>
public sealed record AllAgentConnections(
    IReadOnlyList<AgentConnectionView> Connections,
    IReadOnlyList<AgentClientView> Former,
    IReadOnlyList<AgentClientView> Blocked)
{
    /// <summary>The connections without the one that has <paramref name="connectionId" />.</summary>
    public AllAgentConnections Without(long connectionId) => this with { Connections = Connections.Where(connection => connection.Id != connectionId).ToList() };

    /// <summary>The connections once the client with <paramref name="clientId" /> is blocked at <paramref name="now" />.</summary>
    public AllAgentConnections Blocking(long clientId, DateTimeOffset now)
    {
        AgentClientView? client = Former.FirstOrDefault(former => former.Id == clientId)
            ?? Connections.Where(connection => connection.ClientId == clientId).Select(AgentClientView.From).FirstOrDefault();
        return new AllAgentConnections(
            Connections.Where(connection => connection.ClientId != clientId).ToList(),
            Former.Where(former => former.Id != clientId).ToList(),
            client is null ? Blocked : [.. Blocked, client.BlockedSince(now)]);
    }

    /// <summary>The connections once the client with <paramref name="clientId" /> is no longer blocked.</summary>
    public AllAgentConnections Unblocking(long clientId) => this with { Blocked = Blocked.Where(client => client.Id != clientId).ToList() };
}
