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
    /// <summary>The result of a closed goal, or what the last Status update with an open status says of an open one, null for none, as the database reads it.</summary>
    public static readonly Expression<Func<Goal, GoalStatus?>> STATUS = goal => goal.ClosingUpdate != null
        ? goal.ClosingUpdate.Value
        : goal.StatusUpdates.Where(update => GoalStatusUpdate.OPEN_VALUES.Contains(update.Value)).OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
            .Select(update => (GoalStatus?)update.Value).FirstOrDefault();

    /// <summary>The result of a closed goal, or what the last Status update with an open status says of an open one; null for none.</summary>
    public GoalStatus? Status { get; init; }

    /// <summary>Whether the goal is closed.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Whether a goal is open past its period on <paramref name="today" />, as the database reads it.</summary>
    public static Expression<Func<Goal, bool>> OverdueOn(DateOnly today) => goal => goal.ClosingUpdateId == null && goal.Period.EndsOn < today;

    /// <summary>The summary of a goal on <paramref name="today" />, as the database reads it without the goal's description.</summary>
    public static Expression<Func<Goal, GoalSummary>> ReadOn(DateOnly today)
    {
        Expression<Func<Goal, GoalStatus?, bool, GoalSummary>> summaryOf = (goal, status, isOverdue) => new GoalSummary(goal.Id, goal.Name, goal.TeamId, goal.Team == null ? null : goal.Team.Name, goal.Owner == null ? null : PersonSummary.From(goal.Owner), goal.Period, isOverdue, goal.Visibility)
        {
            Status = status,
            IsClosed = goal.ClosingUpdateId != null,
        };
        ParameterExpression row = Expression.Parameter(typeof(Goal), "row");
        return Expression.Lambda<Func<Goal, GoalSummary>>(Expression.Invoke(summaryOf, row, Expression.Invoke(STATUS, row), Expression.Invoke(OverdueOn(today), row)), row);
    }
}
