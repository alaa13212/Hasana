using Hasana.Application.Portfolios;
using Hasana.Domain.Portfolios;

namespace Hasana.Server.Client.Components;

/// <summary>What every row of a portfolio's table follows, those opened in place included: the columns and Portfolio fields shown, whether completed Delivery projects are listed, and the date it is now, null to write whole dates.</summary>
public sealed record PortfolioTableShape(IReadOnlyList<PortfolioColumn> Columns, IReadOnlyList<PortfolioFieldSummary> Fields, bool IsCompletedShown, DateOnly? Today)
{
    /// <summary>The columns that always show: the name and the summary.</summary>
    private const int FIXED_COLUMN_COUNT = 2;

    /// <summary>The columns that belong to an item's summary, which its card on a phone shows without More fields.</summary>
    private static readonly IReadOnlyList<PortfolioColumn> SUMMARY_COLUMNS =
        [PortfolioColumn.ProjectOwner, PortfolioColumn.MilestoneProgress, PortfolioColumn.LateTasks, PortfolioColumn.StartDate];

    /// <summary>How many columns the table has.</summary>
    public int ColumnCount => FIXED_COLUMN_COUNT + Columns.Count + Fields.Count;

    /// <summary>The columns up to the last one that belongs to the summary.</summary>
    public IEnumerable<PortfolioColumn> ColumnsThroughSummary => Columns.Take(SummaryEnd);

    /// <summary>The columns after the last one that belongs to the summary.</summary>
    public IEnumerable<PortfolioColumn> ColumnsAfterSummary => Columns.Skip(SummaryEnd);

    private int SummaryEnd => Columns.ToList().FindLastIndex(IsInSummary) + 1;

    /// <summary>Whether <paramref name="column" /> belongs to an item's summary; the others fold under More fields on a phone.</summary>
    public static bool IsInSummary(PortfolioColumn column) => SUMMARY_COLUMNS.Contains(column);
}
