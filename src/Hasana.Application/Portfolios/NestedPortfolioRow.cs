using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio nested in another, as its row shows it to a reader who may read it.</summary>
public sealed record NestedPortfolioRow(long PortfolioId, string Name, ItemVisibility Visibility, string TeamName, PortfolioRollup Rollup)
{
    /// <summary>The row of <paramref name="portfolio" />, whose team is loaded, with its <paramref name="rollup" />.</summary>
    public static NestedPortfolioRow From(Portfolio portfolio, PortfolioRollup rollup) => new(portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.Team.Name, rollup);
}
