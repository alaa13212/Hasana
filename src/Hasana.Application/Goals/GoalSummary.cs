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

    /// <summary>The goal <paramref name="form" /> makes, as <paramref name="unsaved" /> shows it until the server has it.</summary>
    public static GoalSummary From(NewGoalForm form, UnsavedGoal unsaved) =>
        new(unsaved.Id, form.Name, form.TeamId, unsaved.TeamName, unsaved.Owner, form.Period!, form.Period!.IsPastOn(unsaved.Today), form.Visibility);

    /// <summary>The goal <paramref name="choice" /> names, as far as it tells; it runs for <paramref name="period" /> when that is left out.</summary>
    public static GoalSummary From(GoalItemChoice choice, GoalPeriod period) => new(choice.Id, choice.Name, null, choice.TeamName, null, choice.Period ?? period, false, ItemVisibility.Public);

    /// <summary>The goal once <paramref name="edit" /> is made to it.</summary>
    public GoalSummary With(GoalEditBase edit) => edit switch
    {
        GoalEditBase.ToName named => this with { Name = named.Name },
        GoalEditBase.ToOwner named => this with { Owner = named.Owner },
        GoalEditBase.ToPeriod moved => this with { Period = moved.Period, IsOverdue = !IsClosed && moved.Period.IsPastOn(moved.Today) },
        GoalEditBase.ToStatus said => this with { Status = said.Status, IsClosed = !GoalStatusUpdate.IsOpen(said.Status), IsOverdue = IsOverdue && GoalStatusUpdate.IsOpen(said.Status) },
        GoalEditBase.ToOpen => this with { Status = null, IsClosed = false },
        GoalEditBase.ToVisibility made => this with { Visibility = made.Visibility },
        _ => this,
    };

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

/// <summary>What a goal being made shows beside its form: an id below 0 that stands for the one it is given, the name of its team, null for an Organisation goal, who makes it and the day.</summary>
public readonly record struct UnsavedGoal(long Id, string? TeamName, PersonSummary? Owner, DateOnly Today);
