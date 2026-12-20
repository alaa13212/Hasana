using Hasana.Application.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio's page: who owns it, who may read it, what the caller may do to it, and the projects in it the caller may read, in the order they were added.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, which lets them change the portfolio.</param>
/// <param name="CanDelete">Whether the caller leads the owning team or a team above it, or is a workspace admin.</param>
public sealed record PortfolioDetail(
    long Id,
    string Name,
    ProjectVisibility Visibility,
    long TeamId,
    string TeamName,
    bool CanEdit,
    bool CanDelete,
    IReadOnlyList<PersonSummary> Members,
    IReadOnlyList<PortfolioProjectRow> Projects)
{
    /// <summary>The page of <paramref name="portfolio" />, whose team is loaded, with what <paramref name="readout" /> holds.</summary>
    public static PortfolioDetail From(Portfolio portfolio, PortfolioReadout readout) =>
        new(portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.TeamId, portfolio.Team.Name, readout.CanEdit, readout.CanDelete, readout.Members, readout.Projects);
}

/// <summary>What a portfolio's page adds to the portfolio: the caller's rights on it, its Portfolio members and the rows of the projects the caller may read.</summary>
public sealed record PortfolioReadout(bool CanEdit, bool CanDelete, IReadOnlyList<PersonSummary> Members, IReadOnlyList<PortfolioProjectRow> Projects);
