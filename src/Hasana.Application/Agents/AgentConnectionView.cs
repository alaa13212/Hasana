using Hasana.Application.People;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>A connection as the connected agents pages list it.</summary>
/// <param name="ClientName">What the client calls itself.</param>
public sealed record AgentConnectionView(
    long Id,
    long ClientId,
    string ClientName,
    string ReturnAddress,
    DateTimeOffset ConnectedAt,
    DateTimeOffset LastUsedAt,
    AgentAccess Access,
    PersonSummary Person)
{
    /// <summary>The view of <paramref name="connection" />, whose client and person are loaded.</summary>
    public static AgentConnectionView From(AgentConnection connection) =>
        new(connection.Id, connection.AgentClientId, connection.AgentClient.Name, connection.ReturnAddress, connection.ConnectedAt, connection.LastUsedAt,
            connection.Access, PersonSummary.From(connection.Person));
}
