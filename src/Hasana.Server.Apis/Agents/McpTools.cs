using Hasana.Application.Agents.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools of the MCP server: those of <see cref="IAgentToolSets" />, and no other.</summary>
internal static class McpTools
{
    public static IEnumerable<McpServerTool> All => AgentTool.All.Select(Create);

    private static McpServerTool Create(AgentTool tool) => McpServerTool.Create(
        tool.Method,
        request => tool.RunnerIn(request.Services!.GetRequiredService<IAgentToolSets>()),
        new McpServerToolCreateOptions
        {
            Name = tool.Name,
            Title = tool.Title,
            Description = tool.Description,
            ReadOnly = tool.IsReadOnly ? true : null,
            UseStructuredContent = tool.HasAnswer,
        });
}
