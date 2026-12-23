using Hasana.Application.People;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A goal as a list of goals shows it.</summary>
/// <param name="TeamId">The id of the goal's team; null for an Organisation goal, as is <paramref name="TeamName" />.</param>
/// <param name="IsOverdue">Whether the goal is open past its period.</param>
public sealed record GoalSummary(long Id, string Name, long? TeamId, string? TeamName, PersonSummary? Owner, GoalPeriod Period, bool IsOverdue)
{
    /// <summary>The summary on <paramref name="today" /> of <paramref name="goal" />, whose team and owner are loaded.</summary>
    public static GoalSummary From(Goal goal, DateOnly today) =>
        new(goal.Id, goal.Name, goal.TeamId, goal.Team?.Name, goal.Owner is null ? null : PersonSummary.From(goal.Owner), goal.Period, goal.Period.IsPastOn(today));
}
