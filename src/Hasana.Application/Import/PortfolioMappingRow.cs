using Hasana.Domain.Import;
using Hasana.Domain.Teams;

namespace Hasana.Application.Import;

/// <summary>A crawled Asana portfolio's row: the Hasana team it goes to, null while teams tie for it or none of its projects goes to one and no workspace admin chose.</summary>
public sealed record PortfolioMappingRow(long PortfolioId, string Name, long? TeamId, string? TeamName) : ITeamMappingRow
{
    long ITeamMappingRow.Id => PortfolioId;

    /// <summary>Whether Asana did not share the portfolio with the latest crawl, which leaves it out of an import.</summary>
    public bool IsUnavailable { get; init; }

    /// <summary>The row of <paramref name="portfolio" />, which goes to <paramref name="team" />.</summary>
    public static PortfolioMappingRow From(AsanaPortfolio portfolio, Team? team) => new(portfolio.Id, portfolio.Name, team?.Id, team?.Name) { IsUnavailable = portfolio.IsUnavailable };
}
