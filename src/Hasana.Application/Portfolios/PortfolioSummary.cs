using Hasana.Domain;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio as a list of portfolios shows it.</summary>
public sealed record PortfolioSummary(long Id, string Name, ItemVisibility Visibility, long TeamId, string TeamName) : INamed
{
    /// <summary>How many of the projects it lists itself the caller may read; null where the summary does not count them.</summary>
    public int? ProjectCount { get; init; }

    /// <summary>The summary of <paramref name="portfolio" />, whose team is loaded.</summary>
    public static PortfolioSummary From(Portfolio portfolio) => new(portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.TeamId, portfolio.Team.Name);

    /// <summary>The summary of <paramref name="portfolio" />, whose team is loaded, listing <paramref name="projectCount" /> projects the caller may read.</summary>
    public static PortfolioSummary From(Portfolio portfolio, int projectCount) => From(portfolio) with { ProjectCount = projectCount };
}
