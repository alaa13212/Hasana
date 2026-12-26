using System.ComponentModel;
using Hasana.Application.Agents;
using Hasana.Application.Goals;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that read goals, each as the agent's person may; everything that changes a goal, its value or its Status updates is left to people.</summary>
[McpServerToolType]
internal sealed class AgentGoalTools(IGoalService goals, IAgentGoalReader reader)
{
    [McpServerTool(Name = "list_goals", Title = "List goals", ReadOnly = true, UseStructuredContent = true)]
    [Description("The goals you may read of one scope: Organisation (the goals of no team), Team with a teamId, or Mine for those your person owns; open ones only unless isClosedShown is true, narrowed by the first and last day of their period, status and owner if you like. " +
                 "goals holds those at the top, each with its team (none for an Organisation goal), owner, period, status, whether it is closed or overdue, how far it is as standing (its measure and the current number, none while it is nowhere) and how many sub-goals it has. " +
                 "Name goals of the list in openedIds to get their sub-goals too, under opened. periods and owners are those of every goal in the scope, to narrow by. Read one with get_goal; no tool changes a goal.")]
    public Task<GoalList> ListGoalsAsync([Description("Which goals to list.")] GoalsQuery query, CancellationToken cancellationToken) => goals.GetGoalsAsync(query, cancellationToken);

    [McpServerTool(Name = "get_goal", Title = "Get a goal", ReadOnly = true, UseStructuredContent = true)]
    [Description("A goal with its team, owner, period, status, visibility, Goal members and description as Markdown. progress says how it is measured, the number it is at, the same for every reader, and its newest values, with valueCount how many there are. " +
                 "subgoals and work (projects and portfolios) are what is connected to it that you may read, each with its weight and whether it counts towards the goal, and parents the goals it sits under; hiddenItems only counts, by kind, the connected items you may not read. " +
                 "It has the latest Status update in full, with how far the goal was then and its likes, and the earlier ones by title; an update that is isClosing closed the goal with its result. No tool changes a goal, sets its value or posts its Status updates. " +
                 AgentToolText.INLINE_FILES)]
    public Task<AgentGoalDetail> GetGoalAsync([Description("The goal's id.")] long goalId, CancellationToken cancellationToken,
        [Description("The id of an earlier Status update to read in full, as requestedStatusUpdate.")] long? statusUpdateId = null) => reader.GetGoalAsync(goalId, statusUpdateId, cancellationToken);
}
