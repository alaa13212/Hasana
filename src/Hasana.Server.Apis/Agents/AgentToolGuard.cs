using System.Security.Claims;
using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Application.Reading;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>
///     What every tool call passes: a connection gets no tool that needs more access than its person gave it, and a
///     refusal reaches the agent as its reason, one of several tasks with each task in the way, one of a Form's answers with each question in the
///     way, one of too many unsent files with the limit, and one for want of a Form with the id of each Form of the team and a link to it.
/// </summary>
internal static class AgentToolGuard
{
    private static readonly HashSet<string?> REVIEW_TOOLS = [.. AgentTool.All.Where(tool => tool.Access == AgentAccess.ReadChangeAndReview).Select(tool => tool.Name)];

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Guard(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            AgentAccess access = AccessOf(context.User);
            bool isRead = context.MatchedPrimitive is McpServerTool { ProtocolTool.Annotations.ReadOnlyHint: true };
            if (access == AgentAccess.ReadOnly && !isRead)
                return Refused(TextOf(new RefusedException(Refusal.AgentIsReadOnly)));

            if (IsReviewOutOfReach(context.Params?.Name, access))
                return Refused(TextOf(new RefusedException(Refusal.AgentMayNotReview)));

            try
            {
                return isRead ? await context.Services!.GetRequiredService<IReadSharing>().ReadTogetherAsync(() => next(context, cancellationToken).AsTask()) : await next(context, cancellationToken);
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

    /// <summary>Lists the tools that answer reviews only to a connection that may review.</summary>
    public static McpRequestHandler<ListToolsRequestParams, ListToolsResult> Narrow(McpRequestHandler<ListToolsRequestParams, ListToolsResult> next) =>
        async (context, cancellationToken) =>
        {
            ListToolsResult listed = await next(context, cancellationToken);
            AgentAccess access = AccessOf(context.User);
            listed.Tools = listed.Tools.Where(tool => !IsReviewOutOfReach(tool.Name, access)).ToList();
            return listed;
        };

    private static AgentAccess AccessOf(ClaimsPrincipal? agent) =>
        Enum.TryParse(agent?.FindFirstValue(AgentClaims.ACCESS), out AgentAccess access) ? access : AgentAccess.ReadOnly;

    private static bool IsReviewOutOfReach(string? toolName, AgentAccess access) =>
        access < AgentAccess.ReadChangeAndReview && REVIEW_TOOLS.Contains(toolName);

    private static CallToolResult Refused(string text) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = text }] };

    private static string TextOf(RefusedException refused) => refused switch
    {
        SelectionRefusedException selection => $"{refused.Message} Nothing was changed. Each task in the way, with its reason:\n{string.Join('\n', selection.Tasks.Select(LineOf))}",
        AnswersRefusedException answers => $"{refused.Message} Nothing was sent. Each question in the way, with its reason:\n{string.Join('\n', answers.Answers.Select(LineOf))}",
        { Reason: Refusal.MoreReadersNotConfirmed } =>
            $"{refused.Message} Nothing was changed. Warning: this lists a private task where more people can read it or its subtasks. Ask your person, and call again with hasConfirmedReaders true if they agree.",
        { Reason: Refusal.TooManyUnsentFiles } =>
            $"{refused.Message} Nothing was changed. Your person and their agents can upload at most {Attachment.MAX_UNSENT} files at the same time, the files of this call included, together at most {Attachment.MAX_UNSENT_SIZE_LIMITS} times the size limit for one file. Send fewer files at once, or try again shortly.",
        _ => refused.Message,
    };

    private static string TextOf(FormRequiredException required, IHasanaAddress hasana) =>
        $"{required.Message} Nothing was changed. The team takes tasks from an agent only through its forms, which you can read with get_form and send with send_form, or your person can fill in:\n{string.Join('\n', required.Forms.Select(form => $"{form.Id} \"{form.Name}\": {hasana.Root}{FormLink.PathOf(form.LinkKey)}"))}";

    /// <summary>The id of the question, its words when the Form has it, and the reason.</summary>
    private static string LineOf(AnswerRefusal answer) => answer.Question.Length == 0 ? $"{answer.QuestionId}: {answer.Reason}" : $"{answer.QuestionId} \"{answer.Question}\": {answer.Reason}";

    /// <summary>The id of the task, its name when the agent's person may read it, and the reason.</summary>
    private static string LineOf(BlockingTask task) => task.Name is null ? $"{task.TaskId}: {task.Reason}" : $"{task.TaskId} \"{task.Name}\": {task.Reason}";
}
