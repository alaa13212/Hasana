using System.Linq.Expressions;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;

namespace Hasana.Application.AccessRequests;

/// <summary>A project, portfolio or goal that a portfolio lists or a goal is connected to and the reader may not read, with the name of its team.</summary>
public sealed class HiddenListing : IAccessItemReference
{
    /// <summary>The listing of what a portfolio lists, as the database reads it.</summary>
    public static readonly Expression<Func<PortfolioItem, HiddenListing>> FROM_PORTFOLIO_ITEM = item => new HiddenListing
    {
        Id = item.Id,
        ProjectId = item.ProjectId,
        PortfolioId = item.NestedPortfolioId,
        GoalId = null,
        TeamName = item.Project != null ? item.Project.Team.Name : item.NestedPortfolio!.Team.Name,
    };

    /// <summary>The listing of the project, portfolio or goal a goal is connected to, as the database reads it.</summary>
    public static readonly Expression<Func<GoalConnection, HiddenListing>> FROM_GOAL_CONNECTION = connection => new HiddenListing
    {
        Id = connection.Id,
        ProjectId = connection.ProjectId,
        PortfolioId = connection.PortfolioId,
        GoalId = connection.SubgoalId,
        TeamName = connection.Project != null ? connection.Project.Team.Name : connection.Portfolio != null ? connection.Portfolio.Team.Name : connection.Subgoal!.Team!.Name,
    };

    /// <summary>The id of the listing, which grows in the order items were added.</summary>
    public long Id { get; init; }

    public long? ProjectId { get; init; }

    public long? PortfolioId { get; init; }

    public long? GoalId { get; init; }

    /// <summary>The name of the item's team; null for an Organisation goal.</summary>
    public string? TeamName { get; init; }
}
