// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Goals;
using Hasana.Domain.Goals;

namespace Hasana.Application.Agents;

/// <summary>A goal in short, as an agent's search finds it: its team, null for an Organisation goal, its Goal period, its status, null for none, and whether it is closed.</summary>
public sealed record AgentGoal(long Id, string Name, string? TeamName, GoalPeriod Period, GoalStatus? Status, bool IsClosed)
{
    /// <summary>The row for <paramref name="goal" />.</summary>
    public static AgentGoal From(GoalSummary goal) => new(goal.Id, goal.Name, goal.TeamName, goal.Period, goal.Status, goal.IsClosed);

    /// <summary>The goal of <paramref name="detail" /> in short.</summary>
    public static AgentGoal From(GoalDetail detail) => new(detail.Id, detail.Name, detail.TeamName, detail.Period, detail.Status, detail.IsClosed);
}
