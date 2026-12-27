using Hasana.Application.Goals;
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
    IReadOnlyList<PortfolioFieldAnswer> Values) : IPortfolioRow
{
    /// <summary>The id of the team that owns it.</summary>
    public long TeamId { get; init; }

    /// <summary>The goals it is connected to that the reader may read, the period that ends first leading, then by name.</summary>
    public IReadOnlyList<GoalSummary> Goals { get; init; } = [];

    /// <summary>Whether <paramref name="column" /> applies to a nested portfolio.</summary>
    public static bool IsColumnApplicable(PortfolioColumn column) => column is PortfolioColumn.OwningTeam or PortfolioColumn.Goals;

    /// <summary>The row once <paramref name="form" /> sets one of its values.</summary>
    public NestedPortfolioRow With(PortfolioFieldValueForm form) => this with { Values = PortfolioFieldAnswer.With(Values, form) };

    /// <summary>The row of <paramref name="listing" /> with what <paramref name="readout" /> holds of the portfolio it lists.</summary>
    public static NestedPortfolioRow From(PortfolioListing listing, NestedPortfolioReadout readout) =>
        new(listing.Item.Id, readout.Portfolio.Id, readout.Portfolio.Name, readout.Portfolio.Visibility, readout.Portfolio.Team.Name, readout.Rollup,
            listing.Item.Values.Select(PortfolioFieldAnswer.From).ToList())
        {
            TeamId = readout.Portfolio.TeamId,
            Goals = listing.Goals,
        };

    /// <summary>The row of <paramref name="portfolio" /> just nested, which the other portfolio lists by no id yet.</summary>
    public static NestedPortfolioRow FromAdded(PortfolioSummary portfolio) =>
        new(0, portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.TeamName, portfolio.Rollup ?? PortfolioRollup.None, []) { TeamId = portfolio.TeamId };
}

/// <summary>What a nested portfolio's row shows of it: the portfolio, whose team is loaded, and its rollup.</summary>
public sealed record NestedPortfolioReadout(Portfolio Portfolio, PortfolioRollup Rollup);
