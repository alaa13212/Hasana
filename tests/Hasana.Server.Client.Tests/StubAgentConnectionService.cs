using Hasana.Application.Agents;
using Hasana.Application.People;
using Hasana.Domain.Agents;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IAgentConnectionService" /> whose connections the test sets and whose changes it records.</summary>
internal sealed class StubAgentConnectionService : IAgentConnectionService
{
    public const string MCP_ADDRESS = "https://hasana.alnoor.example/mcp";

    public static readonly DateTimeOffset CONNECTED = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    public List<AgentConnectionView> Connections { get; } =
    [
        new AgentConnectionView(4, "Desk helper", "desk.example", "https://desk.example/callback", CONNECTED, CONNECTED.AddHours(1),
            AgentAccess.ReadOnly, new PersonSummary(7, "سارة", "sara@alnoor.example")),
    ];

    public List<BlockedAgentClient> Blocked { get; } = new();

    public List<long> Revoked { get; } = new();

    public List<long> BlockedConnections { get; } = new();

    public List<long> Unblocked { get; } = new();

    public Task<OwnAgentConnections> GetOwnAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new OwnAgentConnections(MCP_ADDRESS, Connections.ToList()));

    public Task<AllAgentConnections> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AllAgentConnections(Connections.ToList(), Blocked.ToList()));

    public Task RevokeAsync(long connectionId, CancellationToken cancellationToken)
    {
        Revoked.Add(connectionId);
        Connections.RemoveAll(connection => connection.Id == connectionId);
        return Task.CompletedTask;
    }

    public Task BlockClientAsync(long connectionId, CancellationToken cancellationToken)
    {
        BlockedConnections.Add(connectionId);
        AgentConnectionView connection = Connections.Single(candidate => candidate.Id == connectionId);
        Connections.Remove(connection);
        Blocked.Add(new BlockedAgentClient(9, connection.ClientName, [connection.ReturnAddress], CONNECTED.AddHours(2)));
        return Task.CompletedTask;
    }

    public Task UnblockClientAsync(long clientId, CancellationToken cancellationToken)
    {
        Unblocked.Add(clientId);
        Blocked.RemoveAll(client => client.Id == clientId);
        return Task.CompletedTask;
    }
}
