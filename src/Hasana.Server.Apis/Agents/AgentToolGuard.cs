using System.Security.Claims;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Domain.Agents;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>
///     What every tool call passes: a connection that may only read gets no tool that is not marked read only, and a
///     refusal reaches the agent as its reason, one of several tasks with each task in the way.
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
        new() { IsError = true, Content = [new TextContentBlock { Text = TextOf(refused) }] };

    private static string TextOf(RefusedException refused) => refused is SelectionRefusedException selection
        ? $"{refused.Message} Nothing was changed. Each task in the way, with its reason:\n{string.Join('\n', selection.Tasks.Select(LineOf))}"
        : refused.Message;

    /// <summary>The id of the task, its name when the agent's person may read it, and the reason.</summary>
    private static string LineOf(BlockingTask task) => task.Name is null ? $"{task.TaskId}: {task.Reason}" : $"{task.TaskId} \"{task.Name}\": {task.Reason}";
}
