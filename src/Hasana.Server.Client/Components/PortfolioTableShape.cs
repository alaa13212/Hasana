using Hasana.Application.Portfolios;
using Hasana.Domain.Portfolios;

namespace Hasana.Server.Client.Components;

/// <summary>What every row of a portfolio's table follows, those opened in place included: the columns and Portfolio fields shown and whether completed Delivery projects are listed.</summary>
public sealed record PortfolioTableShape(IReadOnlyList<PortfolioColumn> Columns, IReadOnlyList<PortfolioFieldSummary> Fields, bool IsCompletedShown)
{
    /// <summary>The columns that always show: the name and the summary.</summary>
    private const int FIXED_COLUMN_COUNT = 2;

    /// <summary>How many columns the table has.</summary>
    public int ColumnCount => FIXED_COLUMN_COUNT + Columns.Count + Fields.Count;
}
