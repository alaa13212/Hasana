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
        new AgentConnectionView(4, 9, "Desk helper", "https://desk.example/callback", CONNECTED, CONNECTED.AddHours(1),
            AgentAccess.ReadOnly, new PersonSummary(7, "سارة", "sara@alnoor.example")),
    ];

    public List<AgentClientView> Former { get; } = new();

    public List<AgentClientView> Blocked { get; } = new();

    public List<long> Revoked { get; } = new();

    public List<long> BlockedClients { get; } = new();

    public List<long> Unblocked { get; } = new();

    public Task<OwnAgentConnections> GetOwnAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new OwnAgentConnections(MCP_ADDRESS, Connections.ToList()));

    public Task<AllAgentConnections> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AllAgentConnections(Connections.ToList(), Former.ToList(), Blocked.ToList()));

    public Task RevokeAsync(long connectionId, CancellationToken cancellationToken)
    {
        Revoked.Add(connectionId);
        Connections.RemoveAll(connection => connection.Id == connectionId);
        return Task.CompletedTask;
    }

    public Task BlockClientAsync(long clientId, CancellationToken cancellationToken)
    {
        BlockedClients.Add(clientId);
        Connections.RemoveAll(connection => connection.ClientId == clientId);
        Former.RemoveAll(client => client.Id == clientId);
        Blocked.Add(new AgentClientView(clientId, "Desk helper", ["https://desk.example/callback"], CONNECTED.AddHours(2)));
        return Task.CompletedTask;
    }

    public Task UnblockClientAsync(long clientId, CancellationToken cancellationToken)
    {
        Unblocked.Add(clientId);
        Blocked.RemoveAll(client => client.Id == clientId);
        return Task.CompletedTask;
    }
}
