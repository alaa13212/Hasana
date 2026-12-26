using Hasana.Application.Goals;
using Hasana.Domain.Portfolios;

namespace Hasana.Application.Portfolios;

/// <summary>What a portfolio holds of a project or portfolio it lists: the item, whose values are loaded, and the goals the listed one is connected to that the reader may read.</summary>
public sealed record PortfolioListing(PortfolioItem Item, IReadOnlyList<GoalSummary> Goals)
{
    /// <summary>Whether the reader works on the listed project.</summary>
    public bool CanEdit { get; init; }
}
