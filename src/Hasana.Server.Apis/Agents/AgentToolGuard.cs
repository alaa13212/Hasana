using System.Security.Claims;
using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Extensions;
using Hasana.Application.Reading;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>
///     What every tool call passes: a connection gets no tool that needs more access than its person gave it, a refusal reaches the agent as
///     <see cref="AgentRefusalWriter" /> writes it, and a wrong argument by its name with what it takes.
/// </summary>
internal static class AgentToolGuard
{
    private static readonly Dictionary<string, AgentAccess> NEEDED = AgentTool.All.ToDictionary(tool => tool.Name, tool => tool.Access);

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Guard(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            AgentAccess access = AccessOf(context.User);
            AgentAccess needed = NeededFor(context.Params?.Name);
            AgentRefusalWriter writer = new(context.Services!.GetRequiredService<IRefusalTexts>(), context.Services!.GetRequiredService<IHasanaAddress>());
            if (access < needed)
                return Refused(writer.TextOf(new RefusedException(access == AgentAccess.ReadOnly ? Refusal.AgentIsReadOnly : Refusal.AgentMayNotReview)));

            try
            {
                return needed == AgentAccess.ReadOnly ? await context.Services!.GetRequiredService<IReadSharing>().ReadTogetherAsync(() => next(context, cancellationToken).AsTask()) : await next(context, cancellationToken);
            }
            catch (RefusedException refused)
            {
                return Refused(writer.TextOf(refused));
            }
            catch (Exception exception) when (exception is not OperationCanceledException && AgentArguments.FindWrong(context.Params) is { } wrong)
            {
                return Refused(wrong);
            }
        };

    /// <summary>Lists to a connection the tools its access allows, without the schemas of their answers.</summary>
    public static McpRequestHandler<ListToolsRequestParams, ListToolsResult> Narrow(McpRequestHandler<ListToolsRequestParams, ListToolsResult> next) =>
        async (context, cancellationToken) =>
        {
            ListToolsResult listed = await next(context, cancellationToken);
            AgentAccess access = AccessOf(context.User);
            listed.Tools = listed.Tools.Where(tool => NeededFor(tool.Name) <= access).Select(WithoutAnswer).ToList();
            return listed;
        };

    private static AgentAccess AccessOf(ClaimsPrincipal? agent) =>
        Enum.TryParse(agent?.FindFirstValue(AgentClaims.ACCESS), out AgentAccess access) ? access : AgentAccess.ReadOnly;

    /// <summary>The least access the tool named <paramref name="toolName" /> needs; that of a change for a name no tool has.</summary>
    private static AgentAccess NeededFor(string? toolName) =>
        toolName is not null && NEEDED.TryGetValue(toolName, out AgentAccess needed) ? needed : AgentAccess.ReadAndChange;

    /// <summary>A copy of <paramref name="tool" /> that leaves out the schema of its answer.</summary>
    private static Tool WithoutAnswer(Tool tool) => new()
    {
        Name = tool.Name,
        Title = tool.Title,
        Description = tool.Description,
        InputSchema = tool.InputSchema,
        Annotations = tool.Annotations,
        Icons = tool.Icons,
        Meta = tool.Meta,
    };

    private static CallToolResult Refused(string text) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = text }] };
}
