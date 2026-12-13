using Hasana.Application.People;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>A connection as the connected agents pages list it.</summary>
/// <param name="ClientName">What the client calls itself.</param>
/// <param name="ClientHost">The host of the client's metadata document, or null when the client registered itself.</param>
public sealed record AgentConnectionView(
    long Id,
    string ClientName,
    string? ClientHost,
    string ReturnAddress,
    DateTimeOffset ConnectedAt,
    DateTimeOffset LastUsedAt,
    AgentAccess Access,
    PersonSummary Person);
