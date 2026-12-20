using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio nested in another, as its row shows it to a reader who may read it.</summary>
public sealed record NestedPortfolioRow(long PortfolioId, string Name, ItemVisibility Visibility, string TeamName, PortfolioRollup Rollup);
