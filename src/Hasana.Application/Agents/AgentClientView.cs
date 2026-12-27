using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>A client that has no connection now, as the agent connections page lists it; <c>BlockedAt</c> is null while it is not blocked.</summary>
public sealed record AgentClientView(long Id, string Name, IReadOnlyList<string> ReturnAddresses, DateTimeOffset? BlockedAt = null)
{
    public static AgentClientView From(AgentClient client) => new(client.Id, client.Name, client.ReturnAddresses, client.BlockedAt);

    /// <summary>The client <paramref name="connection" /> goes through.</summary>
    public static AgentClientView From(AgentConnectionView connection) => new(connection.ClientId, connection.ClientName, [connection.ReturnAddress]);

    /// <summary>The client once blocked at <paramref name="now" />.</summary>
    public AgentClientView BlockedSince(DateTimeOffset now) => this with { BlockedAt = now };
}
