using System.ComponentModel;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools that read the Rules of projects and Intakes and their runs, each as the agent's person may; making, changing, ordering, switching and deleting Rules is left to people.</summary>
public interface IAgentRuleTools
{
    [AgentTool("list_rules", "List Rules", Access = AgentAccess.ReadOnly)]
    [Description("The Rules of a project, or with teamId those of that team's Intake, in the order they run; give exactly one of the two. Each has what starts it (trigger), the filter a task must pass (conditions), what it does in order (actions), the branches that ends in, whether it is on, its last save and its latest run. " +
                 "Of each set of branches a task takes the first whose conditions it passes, isOtherwise when it passes none; a branch has its own actions and may end in branches too. A branch's position, and an action's in faults (actionPosition) and in runs, counts all of the Rule's from the top, those in branches included. All conditions are checked once, before the first action. " +
                 "A health other than Works is the mark Needs fixing: SkipsActions skips the actions that miss something, Stops, also for something a condition of any branch misses, does not run at all, and faults say what is missed, in which step and why. " +
                 "names says what the ids in its steps are called; one that isPrivate is something you may not read, one without a name that is not isPrivate is gone, the value set on a private field is left out, and a condition on a CustomField without a customName is on a private field. A Duration field's values, in a condition or set by an action, are in seconds. Rules are paused while their project is completed. The trigger ExpectedDelivered is that everything expected of a task is delivered; the action AddExpected adds the expected deliverables the task has not got yet. No tool makes, changes, orders, switches or deletes a Rule.")]
    Task<AgentRules> ListRulesAsync(
        CancellationToken cancellationToken,
        [Description("The project whose Rules to list.")] long? projectId = null,
        [Description("The team whose Intake's Rules to list.")] long? teamId = null);

    [AgentTool("list_rule_runs", "List the runs of a Rule", Access = AgentAccess.ReadOnly)]
    [Description("The runs of a Rule of a project or an Intake in the last 30 days, the newest first: when, on which task, what happened to the task (trigger), who or which Rule did that (setOffBy, none for a day that came), which branches the task took (route: each within the one before it, with didMatchNone when no branch of a further set matched) and what became of each action on the way, by its position in the whole Rule as it was then, with the reason of one that was skipped and, in note, NobodyMentioned for a comment added without a mention, there being nobody to mention, or ExpectedLimitReached for expected deliverables of which some or all were left out, a task having at most 20. " +
                 "A run that isStopped did nothing, set off too often by other Rules. A task you may not read is 'Private task', and its run tells no route, only numbers its own actions from 1 and says which were skipped. names says what the ids in the route and the actions are called, as for list_rules. " +
                 "50 at a time, with a cursor for the next page, up to the newest 1,000; total counts them all.")]
    Task<AgentPage<AgentRuleRun>> ListRuleRunsAsync(
        [Description("The Rule's id.")] long ruleId,
        CancellationToken cancellationToken,
        [Description("The cursor the last page gave; none for the first page.")] string? cursor = null);
}
