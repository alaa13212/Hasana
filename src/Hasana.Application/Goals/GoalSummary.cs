using System.Linq.Expressions;
using Hasana.Application.People;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Goals;

/// <summary>A goal as a list of goals shows it.</summary>
/// <param name="TeamId">The id of the goal's team; null for an Organisation goal, as is <paramref name="TeamName" />.</param>
/// <param name="IsOverdue">Whether the goal is open past its period.</param>
public sealed record GoalSummary(long Id, string Name, long? TeamId, string? TeamName, PersonSummary? Owner, GoalPeriod Period, bool IsOverdue, ItemVisibility Visibility)
{
    /// <summary>The summary of a goal on <paramref name="today" />, as the database reads it without the goal's description.</summary>
    public static Expression<Func<Goal, GoalSummary>> ReadOn(DateOnly today) => goal =>
        new GoalSummary(goal.Id, goal.Name, goal.TeamId, goal.Team == null ? null : goal.Team.Name, goal.Owner == null ? null : PersonSummary.From(goal.Owner), goal.Period, goal.Period.IsPastOn(today), goal.Visibility);
}
