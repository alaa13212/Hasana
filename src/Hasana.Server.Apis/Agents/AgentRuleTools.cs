using System.ComponentModel;
using Hasana.Application.Agents;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that read the Rules of projects and Intakes and their runs, each as the agent's person may; making, changing, ordering, switching and deleting Rules is left to people.</summary>
[McpServerToolType]
internal sealed class AgentRuleTools(IAgentRuleReader reader)
{
    [McpServerTool(Name = "list_rules", Title = "List Rules", ReadOnly = true, UseStructuredContent = true)]
    [Description("The Rules of a project, or with teamId those of that team's Intake, in the order they run; give exactly one of the two. Each has what starts it (trigger), the filter a task must pass (conditions), what it does in order (actions), whether it is on, its last save and its latest run. " +
                 "A health other than Works is the mark Needs fixing: SkipsActions skips the actions that miss something, Stops does not run at all, and faults say what is missed, in which step and why. " +
                 "names says what the ids in its steps are called; one that isPrivate is something you may not read, one without a name that is not isPrivate is gone, the value set on a private field is left out, and a condition on a CustomField without a customName is on a private field. Rules are paused while their project is completed. No tool makes, changes, orders, switches or deletes a Rule.")]
    public Task<AgentRules> ListRulesAsync(
        CancellationToken cancellationToken,
        [Description("The project whose Rules to list.")] long? projectId = null,
        [Description("The team whose Intake's Rules to list.")] long? teamId = null) => reader.ListRulesAsync(projectId, teamId, cancellationToken);

    [McpServerTool(Name = "list_rule_runs", Title = "List the runs of a Rule", ReadOnly = true, UseStructuredContent = true)]
    [Description("The runs of a Rule of a project or an Intake in the last 30 days, the newest first: when, on which task, what happened to the task (trigger), who or which Rule did that (setOffBy, none for a day that came) and what became of each action, with the reason of one that was skipped. " +
                 "A run that isStopped did nothing, set off too often by other Rules. A task you may not read is 'Private task', and its run only numbers the actions and says which were skipped. names says what the ids in the actions are called, as for list_rules. " +
                 "50 at a time, with a cursor for the next page, up to the newest 1,000; total counts them all.")]
    public Task<AgentPage<AgentRuleRun>> ListRuleRunsAsync(
        [Description("The Rule's id.")] long ruleId,
        CancellationToken cancellationToken,
        [Description("The cursor the last page gave; none for the first page.")] string? cursor = null) => reader.ListRunsAsync(ruleId, cursor, cancellationToken);
}
