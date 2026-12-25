using System.Security.Claims;
using Hasana.Application.Agents;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Domain.Agents;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>
///     What every tool call passes: a connection that may only read gets no tool that is not marked read only, and a
///     refusal reaches the agent as its reason, one of several tasks with each task in the way and one for want of a Form with a link to each Form of the team.
/// </summary>
internal static class AgentToolGuard
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Guard(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            bool canChange = context.User?.FindFirstValue(AgentClaims.ACCESS) == nameof(AgentAccess.ReadAndChange);
            if (!canChange && context.MatchedPrimitive is not McpServerTool { ProtocolTool.Annotations.ReadOnlyHint: true })
                return Refused(TextOf(new RefusedException(Refusal.AgentIsReadOnly)));

            try
            {
                return await next(context, cancellationToken);
            }
            catch (FormRequiredException required)
            {
                return Refused(TextOf(required, context.Services!.GetRequiredService<IHasanaAddress>()));
            }
            catch (RefusedException refused)
            {
                return Refused(TextOf(refused));
            }
        };

    private static CallToolResult Refused(string text) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = text }] };

    private static string TextOf(RefusedException refused) => refused is SelectionRefusedException selection
        ? $"{refused.Message} Nothing was changed. Each task in the way, with its reason:\n{string.Join('\n', selection.Tasks.Select(LineOf))}"
        : refused.Message;

    private static string TextOf(FormRequiredException required, IHasanaAddress hasana) =>
        $"{required.Message} Nothing was changed. The team takes tasks from an agent only through its forms, which your person can fill in:\n{string.Join('\n', required.Forms.Select(form => $"\"{form.Name}\": {hasana.Root}{FormLink.PathOf(form.LinkKey)}"))}";

    /// <summary>The id of the task, its name when the agent's person may read it, and the reason.</summary>
    private static string LineOf(BlockingTask task) => task.Name is null ? $"{task.TaskId}: {task.Reason}" : $"{task.TaskId} \"{task.Name}\": {task.Reason}";
}
