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
                 "with the withdrawn Recorded decisions apart. Text narrows to the words of the question, answer, what or why; deciderId to one decider; source to the words of a task's name. " +
                 "50 a page; pages asks for that many from the newest, and hasMore says there are more.")]
    public Task<ProjectDecisions> ListDecisionsAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken) => decisions.GetAsync(query, cancellationToken);

    [McpServerTool(Name = "record_decision", Title = "Record a decision", UseStructuredContent = true)]
    [Description("Records on a project a decision made outside Hasana, such as in a meeting: what was decided in one line, why as Markdown (Mentions are links such as [Huda](hasana:person/12), and those mentioned are told; nobody else is), " +
                 "the ids of the people who decided (none when no one in Hasana did), the date decided (yyyy-MM-dd, not after today) and the ids of the tasks it is about, each one you may read. " +
                 "It is never a task, and needs the right to change the project.")]
    public async Task<CreatedItem> RecordDecisionAsync(RecordDecisionForm decision, CancellationToken cancellationToken) => new(await recorded.RecordAsync(decision, cancellationToken));
}
