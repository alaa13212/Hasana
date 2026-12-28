using System.Text.Json.Nodes;
using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Cli.SignIn;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Cli;

/// <summary>Calls tools of the MCP server as the person signed in.</summary>
internal sealed class ToolCaller(CliHost host, SignInKeeper keeper)
{
    /// <summary>How long one call may take, its files included.</summary>
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromMinutes(10);

    public async Task<CallToolResult> CallAsync(AgentTool tool, JsonObject arguments, CancellationToken cancellationToken)
    {
        HttpClientTransportOptions options = new()
        {
            Endpoint = new Uri(keeper.SignIn.Address + AgentAddresses.MCP_PATH),
            TransportMode = HttpTransportMode.StreamableHttp,
        };
        using HttpClient http = new(new AccessTokenHandler(keeper) { InnerHandler = host.NewHandler() }) { Timeout = TIMEOUT };
        await using HttpClientTransport transport = new(options, http);
        await using McpClient client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        return await client.CallToolAsync(tool.Name, arguments.ToDictionary(argument => argument.Key, object? (argument) => argument.Value), cancellationToken: cancellationToken);
    }
}
