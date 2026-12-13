using Hasana.Application.Agents;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Agents;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentConnectionService(
    HasanaDbContext db,
    ICurrentSession session,
    ICurrentPerson currentPerson,
    IHasanaAddress hasana,
    TimeProvider clock) : IAgentConnectionService
{
    public async Task<OwnAgentConnections> GetOwnAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        IReadOnlyList<AgentConnectionView> connections = await ReadAsync(Live().Where(connection => connection.PersonId == personId), cancellationToken);
        return new OwnAgentConnections(hasana.Root + AgentAddresses.MCP_PATH, connections);
    }

    public async Task<AllAgentConnections> GetAllAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        IReadOnlyList<AgentConnectionView> connections = await ReadAsync(Live(), cancellationToken);
        List<AgentClient> blocked = await db.AgentClients.AsNoTracking().Where(client => client.BlockedAt != null)
            .OrderByDescending(client => client.BlockedAt).ToListAsync(cancellationToken);
        return new AllAgentConnections(connections,
            blocked.Select(client => new BlockedAgentClient(client.Id, client.Name, client.ReturnAddresses, client.BlockedAt!.Value)).ToList());
    }

    public async Task RevokeAsync(long connectionId, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        bool isAdmin = await db.People.AnyAsync(person => person.Id == personId && person.IsWorkspaceAdmin, cancellationToken);
        if (!await db.AgentConnections.AnyAsync(connection => connection.Id == connectionId && (isAdmin || connection.PersonId == personId), cancellationToken))
            throw new RefusedException(Refusal.UnknownAgentConnection);

        DateTimeOffset now = clock.GetUtcNow();
        await db.AgentConnections.Where(connection => connection.Id == connectionId && connection.EndedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(connection => connection.EndedAt, now)
                .SetProperty(connection => connection.EncryptedProviderToken, (string?)null), cancellationToken);
    }

    public async Task BlockClientAsync(long connectionId, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        long clientId = await db.AgentConnections.Where(connection => connection.Id == connectionId).Select(connection => (long?)connection.AgentClientId)
            .SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownAgentConnection);
        await db.ChangeBlockingClientsAsync(async () =>
        {
            DateTimeOffset now = clock.GetUtcNow();
            AgentClient blocked = await db.AgentClients.SingleAsync(client => client.Id == clientId, cancellationToken);
            blocked.BlockedAt ??= now;
            List<AgentConnection> standing = await db.AgentConnections.Include(connection => connection.AgentClient)
                .Where(connection => connection.EndedAt == null).ToListAsync(cancellationToken);
            foreach (AgentConnection connection in standing.Where(connection => connection.AgentClient.IsRecognisedAs(blocked)))
                connection.End(now);

            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task UnblockClientAsync(long clientId, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.AgentClients.Where(client => client.Id == clientId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(client => client.BlockedAt, (DateTimeOffset?)null), cancellationToken);
    }

    private static async Task<IReadOnlyList<AgentConnectionView>> ReadAsync(IQueryable<AgentConnection> connections, CancellationToken cancellationToken)
    {
        List<AgentConnection> read = await connections.Include(connection => connection.AgentClient).Include(connection => connection.Person)
            .OrderByDescending(connection => connection.ConnectedAt).ThenByDescending(connection => connection.Id).ToListAsync(cancellationToken);
        return read.Select(connection => new AgentConnectionView(connection.Id, connection.AgentClient.Name, connection.AgentClient.Host,
            connection.ReturnAddress, connection.ConnectedAt, connection.LastUsedAt, connection.Access, PersonSummary.From(connection.Person))).ToList();
    }

    /// <summary>The connections that still work, of people who are active.</summary>
    private IQueryable<AgentConnection> Live()
    {
        DateTimeOffset unusedSince = clock.GetUtcNow() - AgentConnection.UNUSED_LIFETIME;
        return db.AgentConnections.AsNoTracking()
            .Where(connection => connection.EndedAt == null && connection.LastUsedAt > unusedSince && connection.Person.DeactivatedAt == null);
    }
}
