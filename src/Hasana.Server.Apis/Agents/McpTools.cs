using Hasana.Application.Agents.Tools;
using Hasana.Domain.Agents;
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
            ReadOnly = tool.Access == AgentAccess.ReadOnly ? true : null,
            UseStructuredContent = tool.HasAnswer,
        });
}
