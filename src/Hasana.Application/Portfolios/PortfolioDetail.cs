using Hasana.Application.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio's page: its owner and visibility, the caller's rights, the nested portfolios and projects the caller may read, and how many items are hidden.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, which lets them change the portfolio.</param>
/// <param name="CanDelete">Whether the caller leads the owning team or a team above it, or is a workspace admin.</param>
public sealed record PortfolioDetail(
    long Id,
    string Name,
    ItemVisibility Visibility,
    long TeamId,
    string TeamName,
    bool CanEdit,
    bool CanDelete,
    IReadOnlyList<PersonSummary> Members,
    IReadOnlyList<NestedPortfolioRow> Portfolios,
    IReadOnlyList<PortfolioProjectRow> Projects,
    int HiddenItemCount)
{
    /// <summary>The page of <paramref name="portfolio" />, whose team is loaded, with what <paramref name="readout" /> holds.</summary>
    public static PortfolioDetail From(Portfolio portfolio, PortfolioReadout readout) =>
        new(portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.TeamId, portfolio.Team.Name, readout.CanEdit, readout.CanDelete, readout.Members,
            readout.Portfolios, readout.Projects, readout.HiddenItemCount);
}

/// <summary>
///     What a portfolio's page adds to the portfolio: the caller's rights on it, its Portfolio members, the rows of the nested portfolios and projects the caller
///     may read and how many items the caller may not read.
/// </summary>
public sealed record PortfolioReadout(
    bool CanEdit,
    bool CanDelete,
    IReadOnlyList<PersonSummary> Members,
    IReadOnlyList<NestedPortfolioRow> Portfolios,
    IReadOnlyList<PortfolioProjectRow> Projects,
    int HiddenItemCount);
