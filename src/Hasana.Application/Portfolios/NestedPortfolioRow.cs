using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio nested in another, as its row shows it to a reader who may read it, with the values of the other portfolio's fields it has.</summary>
/// <param name="ItemId">The id by which the other portfolio lists it.</param>
public sealed record NestedPortfolioRow(
    long ItemId,
    long PortfolioId,
    string Name,
    ItemVisibility Visibility,
    string TeamName,
    PortfolioRollup Rollup,
    IReadOnlyList<PortfolioFieldAnswer> Values)
{
    /// <summary>Whether <paramref name="column" /> can say anything of a nested portfolio: only its owning team does.</summary>
    public static bool IsToldBy(PortfolioColumn column) => column == PortfolioColumn.OwningTeam;

    /// <summary>The row of <paramref name="item" />, whose values are loaded, with what <paramref name="readout" /> holds of the portfolio it lists.</summary>
    public static NestedPortfolioRow From(PortfolioItem item, NestedPortfolioReadout readout) =>
        new(item.Id, readout.Portfolio.Id, readout.Portfolio.Name, readout.Portfolio.Visibility, readout.Portfolio.Team.Name, readout.Rollup,
            item.Values.Select(PortfolioFieldAnswer.From).ToList());
}

/// <summary>What a nested portfolio's row shows of it: the portfolio, whose team is loaded, and its rollup.</summary>
public sealed record NestedPortfolioReadout(Portfolio Portfolio, PortfolioRollup Rollup);
