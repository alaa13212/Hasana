using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>A crawled portfolio and the id of the team it goes to as the project rows stand, null for none.</summary>
internal readonly record struct PortfolioTeam(AsanaPortfolio Portfolio, long? TeamId)
{
    /// <summary>Whether an import that takes the portfolio is refused until it has a team.</summary>
    public bool IsTeamMissing => TeamId is null && !Portfolio.IsLeftOut;
}
