using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Agents;

[RemoteService]
public interface IAgentConnectionService
{
    /// <summary>The caller's own connections, newest first.</summary>
    Task<OwnAgentConnections> GetOwnAsync(CancellationToken cancellationToken);

    /// <summary>Every connection and blocked client, for workspace admins only (<see cref="Refusal.NotWorkspaceAdmin" />).</summary>
    Task<AllAgentConnections> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Ends a connection at once, for its person or a workspace admin; anyone else is refused with
    ///     <see cref="Refusal.UnknownAgentConnection" />.
    /// </summary>
    Task RevokeAsync(long connectionId, CancellationToken cancellationToken);

    /// <summary>
    ///     Blocks the client of a connection for everyone: ends every connection of a client recognised as it, and lets no
    ///     such client connect. Workspace admins only.
    /// </summary>
    Task BlockClientAsync(long connectionId, CancellationToken cancellationToken);

    /// <summary>Lifts a block, leaving ended connections ended. Workspace admins only.</summary>
    Task UnblockClientAsync(long clientId, CancellationToken cancellationToken);
}
