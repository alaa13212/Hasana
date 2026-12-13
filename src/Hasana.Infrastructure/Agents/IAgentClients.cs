using Hasana.Application.Refusals;
using Hasana.Domain.Agents;

namespace Hasana.Infrastructure.Agents;

/// <summary>The clients Hasana knows.</summary>
internal interface IAgentClients
{
    /// <summary>
    ///     The client with <paramref name="clientId" />, reading its metadata document when the id is one's address; refuses
    ///     with <see cref="Refusal.UnknownAgentClient" />, <see cref="Refusal.UnreadableClientMetadata" /> or
    ///     <see cref="Refusal.BlockedAgentClient" />.
    /// </summary>
    Task<AgentClient> ResolveAsync(string? clientId, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="client" /> is recognised as one a workspace admin blocked.</summary>
    Task<bool> IsBlockedAsync(AgentClient client, CancellationToken cancellationToken);

    /// <summary>Saves a new client, forgetting the oldest clients nobody connected beyond the number kept.</summary>
    Task AddAsync(AgentClient client, CancellationToken cancellationToken);
}
