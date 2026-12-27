using System.Linq.Expressions;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;

namespace Hasana.Application.Goals;

/// <summary>A goal, project or portfolio that may be connected to a goal.</summary>
/// <param name="TeamName">The name of its team; null for an Organisation goal.</param>
public sealed record GoalItemChoice(long Id, string Name, string? TeamName)
{
    /// <summary>The choice of a goal, as the database reads it.</summary>
    public static readonly Expression<Func<Goal, GoalItemChoice>> FROM_GOAL = goal => new GoalItemChoice(goal.Id, goal.Name, goal.Team == null ? null : goal.Team.Name) { Period = goal.Period };

    /// <summary>The choice of a project, as the database reads it.</summary>
    public static readonly Expression<Func<Project, GoalItemChoice>> FROM_PROJECT = project => new GoalItemChoice(project.Id, project.Name, project.Team.Name) { IsDelivery = project.Kind == ProjectKind.Delivery };

    /// <summary>The choice of a portfolio, as the database reads it.</summary>
    public static readonly Expression<Func<Portfolio, GoalItemChoice>> FROM_PORTFOLIO = portfolio => new GoalItemChoice(portfolio.Id, portfolio.Name, portfolio.Team.Name);

    /// <summary>The Goal period of a goal; null for a project or portfolio.</summary>
    public GoalPeriod? Period { get; init; }

    /// <summary>Whether it is a Delivery project.</summary>
    public bool IsDelivery { get; init; }
}
