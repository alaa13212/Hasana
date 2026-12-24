using System.Linq.Expressions;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;

namespace Hasana.Application.AccessRequests;

/// <summary>A project or portfolio, one of the two ids set, that a portfolio lists or a goal is connected to and the reader may not read, with the name of its team.</summary>
public sealed class HiddenListing
{
    /// <summary>The listing of what a portfolio lists, as the database reads it.</summary>
    public static readonly Expression<Func<PortfolioItem, HiddenListing>> FROM_PORTFOLIO_ITEM = item => new HiddenListing
    {
        Id = item.Id,
        ProjectId = item.ProjectId,
        PortfolioId = item.NestedPortfolioId,
        TeamName = item.Project != null ? item.Project.Team.Name : item.NestedPortfolio!.Team.Name,
    };

    /// <summary>The listing of the project or portfolio a goal is connected to, as the database reads it.</summary>
    public static readonly Expression<Func<GoalConnection, HiddenListing>> FROM_GOAL_CONNECTION = connection => new HiddenListing
    {
        Id = connection.Id,
        ProjectId = connection.ProjectId,
        PortfolioId = connection.PortfolioId,
        TeamName = connection.Project != null ? connection.Project.Team.Name : connection.Portfolio!.Team.Name,
    };

    /// <summary>The id of the listing, which grows in the order items were added.</summary>
    public long Id { get; init; }

    public long? ProjectId { get; init; }

    public long? PortfolioId { get; init; }

    public string TeamName { get; init; } = string.Empty;
}
