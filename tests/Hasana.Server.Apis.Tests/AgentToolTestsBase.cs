using Hasana.Domain.Agents;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Tests that drive the MCP endpoint as the agent of one person of an <see cref="ArtTeamCast" />.</summary>
public abstract class AgentToolTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    /// <summary>The agent of <see cref="Person" />, which may read and change.</summary>
    private protected McpClient Agent { get; private set; } = null!;

    private protected abstract TestWorkspace.Member Person { get; }

    public async ValueTask InitializeAsync()
    {
        Cast = await ArtTeamCast.StartAsync(postgres);
        await PrepareAsync();
        Agent = await OpenAsync(Person);
    }

    public async ValueTask DisposeAsync()
    {
        await Agent.DisposeAsync();
        await Cast.DisposeAsync();
    }

    /// <summary>Adds what every test of the class needs before the agent connects.</summary>
    private protected virtual Task PrepareAsync() => Task.CompletedTask;

    private protected async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);
}
