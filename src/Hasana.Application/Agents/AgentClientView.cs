using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>A client that has no connection now, as the agent connections page lists it; <c>BlockedAt</c> is null while it is not blocked.</summary>
public sealed record AgentClientView(long Id, string Name, IReadOnlyList<string> ReturnAddresses, DateTimeOffset? BlockedAt = null)
{
    public static AgentClientView From(AgentClient client) => new(client.Id, client.Name, client.ReturnAddresses, client.BlockedAt);
}
