using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentClients(HasanaDbContext db, IClientMetadataReader metadata, TimeProvider clock) : IAgentClients
{
    /// <summary>The most clients kept that no connection belongs to and no admin blocked.</summary>
    private const int MAX_UNCONNECTED = 500;

    private const string DOCUMENT_PREFIX = "https://";

    /// <summary>How long a metadata document read is relied on.</summary>
    private static readonly TimeSpan DOCUMENT_LIFETIME = TimeSpan.FromHours(1);

    public async Task<AgentClient> ResolveAsync(string? clientId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(clientId) || clientId.Length > AgentClient.MAX_CLIENT_ID_LENGTH)
            throw new RefusedException(Refusal.UnknownAgentClient);

        AgentClient? known = await db.AgentClients.SingleOrDefaultAsync(client => client.ClientId == clientId, cancellationToken);
        if (known is not null && await IsBlockedAsync(known, cancellationToken))
            throw new RefusedException(Refusal.BlockedAgentClient);

        if (clientId.StartsWith(DOCUMENT_PREFIX, StringComparison.Ordinal))
            known = await ReadDocumentAsync(clientId, known, cancellationToken);

        if (known is null)
            throw new RefusedException(Refusal.UnknownAgentClient);
        if (await IsBlockedAsync(known, cancellationToken))
            throw new RefusedException(Refusal.BlockedAgentClient);

        return known;
    }

    public async Task<bool> IsBlockedAsync(AgentClient client, CancellationToken cancellationToken)
    {
        List<AgentClient> blocked = await db.AgentClients.AsNoTracking().Where(candidate => candidate.BlockedAt != null).ToListAsync(cancellationToken);
        return blocked.Any(client.IsRecognisedAs);
    }

    public async Task AddAsync(AgentClient client, CancellationToken cancellationToken)
    {
        db.AgentClients.Add(client);
        await db.SaveChangesAsync(cancellationToken);
        await db.AgentClients
            .Where(candidate => candidate.BlockedAt == null && !db.AgentConnections.Any(connection => connection.AgentClientId == candidate.Id))
            .OrderByDescending(candidate => candidate.RegisteredAt).ThenByDescending(candidate => candidate.Id)
            .Skip(MAX_UNCONNECTED)
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The client of the metadata document at <paramref name="address" />, read again once it has aged.</summary>
    private async Task<AgentClient> ReadDocumentAsync(string address, AgentClient? known, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (known?.FetchedAt is { } fetched && now - fetched < DOCUMENT_LIFETIME)
            return known;

        ClientMetadata document = await metadata.ReadAsync(address, cancellationToken);
        AgentClient client = known ?? new AgentClient { ClientId = address, IsMetadataDocument = true, RegisteredAt = now };
        client.Name = document.Name;
        client.ReturnAddresses = document.ReturnAddresses;
        client.FetchedAt = now;
        if (known is not null)
        {
            await db.SaveChangesAsync(cancellationToken);
            return client;
        }

        try
        {
            await AddAsync(client, cancellationToken);
            return client;
        }
        catch (DbUpdateException exception) when (exception.IsDuplicate())
        {
            db.ChangeTracker.Clear();
            return await db.AgentClients.SingleAsync(candidate => candidate.ClientId == address, cancellationToken);
        }
    }
}
