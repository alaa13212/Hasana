using System.Security.Claims;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>
///     What every tool call passes: a connection that may only read gets no tool that is not marked read only, and a
///     refusal reaches the agent as its reason.
/// </summary>
internal static class AgentToolGuard
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Guard(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            bool canChange = context.User?.FindFirstValue(AgentClaims.ACCESS) == nameof(AgentAccess.ReadAndChange);
            if (!canChange && context.MatchedPrimitive is not McpServerTool { ProtocolTool.Annotations.ReadOnlyHint: true })
                return Refused(new RefusedException(Refusal.AgentIsReadOnly));

            try
            {
                return await next(context, cancellationToken);
            }
            catch (RefusedException refused)
            {
                return Refused(refused);
            }
        };

    private static CallToolResult Refused(RefusedException refused) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = refused.Message }] };
}
