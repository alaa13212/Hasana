using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio as a list of portfolios shows it.</summary>
public sealed record PortfolioSummary(long Id, string Name, ProjectVisibility Visibility, long TeamId, string TeamName)
{
    /// <summary>The summary of <paramref name="portfolio" />, whose team is loaded.</summary>
    public static PortfolioSummary From(Portfolio portfolio) => new(portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.TeamId, portfolio.Team.Name);
}
