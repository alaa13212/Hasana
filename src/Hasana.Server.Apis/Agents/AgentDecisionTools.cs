using System.ComponentModel;
using Hasana.Application.Decisions;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that read and record a project's Decisions, each as the agent's person could in the app.</summary>
[McpServerToolType]
internal sealed class AgentDecisionTools(IProjectDecisionsService decisions, IRecordedDecisionService recorded)
{
    [McpServerTool(Name = "list_decisions", Title = "List a project's decisions", ReadOnly = true, UseStructuredContent = true)]
    [Description("A project's Decisions, newest first by date decided: the decided Decision requests on the tasks it lists that you may read (asked), and the decisions recorded on it (recorded), " +
                 "with the superseded ones (each naming the Recorded decision that supersedes it in supersededBy, unless that is on a project you may not read) and the withdrawn Recorded decisions apart, paged by supersededPages and withdrawnPages. What the decider of an asked one wrote is in result.words as Markdown, with the option picked in result.picked. Text narrows to the words of the question, answer, what or why; deciderId to one decider; source to the words of a task's name. " +
                 "50 a page; pages asks for that many from the newest, and hasMore says there are more.")]
    public Task<ProjectDecisions> ListDecisionsAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken) => decisions.GetAsync(query, cancellationToken);

    [McpServerTool(Name = "record_decision", Title = "Record a decision", UseStructuredContent = true)]
    [Description("Records on a project a decision made outside Hasana, such as in a meeting: what was decided in one line, why as Markdown (Mentions are links such as [Huda](hasana:person/12), and those mentioned are told; nobody else is), " +
                 "the ids of the people who decided (none when no one in Hasana did), the date decided (yyyy-MM-dd, not after today) and the ids of the tasks it is about, each one you may read. " +
                 "It may supersede earlier decisions of the same project that stand (neither withdrawn nor superseded): Recorded decisions by their id in supersededDecisionIds, and task Decisions by their requestId in supersededRequestIds, " +
                 "as list_decisions gives them. It names at most 50 people, 100 tasks and 50 superseded decisions of both kinds together. The decider, asker and assignee of a superseded task Decision are told. " +
                 "It is never a task, and needs the right to change the project. " +
                 AgentToolText.WRITTEN_MARKDOWN)]
    public async Task<CreatedItem> RecordDecisionAsync(RecordDecisionForm decision, CancellationToken cancellationToken) => new(await recorded.RecordAsync(decision, cancellationToken));
}
