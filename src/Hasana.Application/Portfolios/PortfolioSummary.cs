using Hasana.Application.Teams;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio as a list of portfolios shows it.</summary>
public sealed record PortfolioSummary(long Id, string Name, ItemVisibility Visibility, long TeamId, string TeamName) : IDirectoryItem
{
    /// <summary>What the projects under it that the caller may read sum up to; null where the summary does not count them.</summary>
    public PortfolioRollup? Rollup { get; init; }

    /// <summary>Whether the caller has to do with the portfolio: they were added to it, work in its team or own a project it lists.</summary>
    public bool IsYours { get; init; }

    /// <summary>The summary of <paramref name="portfolio" />, whose team is loaded.</summary>
    public static PortfolioSummary From(Portfolio portfolio) => new(portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.TeamId, portfolio.Team.Name);

    /// <summary>The summary of <paramref name="portfolio" />, whose team is loaded, with what the list of every portfolio adds.</summary>
    public static PortfolioSummary From(Portfolio portfolio, PortfolioDirectoryEntry entry) => From(portfolio) with { Rollup = entry.Rollup, IsYours = entry.IsYours };
}

/// <summary>What the list of every portfolio adds to one: what its projects sum up to and whether the caller has to do with it.</summary>
public readonly record struct PortfolioDirectoryEntry(PortfolioRollup Rollup, bool IsYours);
