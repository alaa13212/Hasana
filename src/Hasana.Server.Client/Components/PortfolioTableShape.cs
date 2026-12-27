using Hasana.Application.Portfolios;
using Hasana.Domain.Portfolios;

namespace Hasana.Server.Client.Components;

/// <summary>What every row of a portfolio's table follows, those opened in place included: the columns and Portfolio fields shown and whether completed Delivery projects are listed.</summary>
public sealed record PortfolioTableShape(IReadOnlyList<PortfolioColumn> Columns, IReadOnlyList<PortfolioFieldSummary> Fields, bool IsCompletedShown)
{
    /// <summary>How many columns say what an item's headline does: its status, progress and dates.</summary>
    public const int HEADLINE_COLUMN_COUNT = 3;

    /// <summary>The columns that always show: the name and the headline.</summary>
    private const int FIXED_COLUMN_COUNT = 1 + HEADLINE_COLUMN_COUNT;

    /// <summary>The columns that belong to an item's summary, which its card on a phone shows without More fields.</summary>
    private static readonly IReadOnlyList<PortfolioColumn> SUMMARY_COLUMNS =
        [PortfolioColumn.ProjectOwner, PortfolioColumn.MilestoneProgress, PortfolioColumn.LateTasks, PortfolioColumn.StartDate];

    /// <summary>The way of counting projects that narrows the rows to those it counts; null for every row.</summary>
    public PortfolioStanding? Standing { get; init; }

    /// <summary>How many columns the table has.</summary>
    public int ColumnCount => FIXED_COLUMN_COUNT + Columns.Count + Fields.Count;

    /// <summary>The columns up to the last one that belongs to the summary.</summary>
    public IEnumerable<PortfolioColumn> ColumnsThroughSummary => Columns.Take(SummaryEnd);

    /// <summary>The columns after the last one that belongs to the summary.</summary>
    public IEnumerable<PortfolioColumn> ColumnsAfterSummary => Columns.Skip(SummaryEnd);

    private int SummaryEnd => Columns.ToList().FindLastIndex(IsInSummary) + 1;

    /// <summary>Whether <paramref name="column" /> belongs to an item's summary; the others fold under More fields on a phone.</summary>
    public static bool IsInSummary(PortfolioColumn column) => SUMMARY_COLUMNS.Contains(column);

    /// <summary>The projects of <paramref name="detail" /> that have a row: those <see cref="Standing" /> counts, else every one but completed Delivery projects that are not shown.</summary>
    public IReadOnlyList<PortfolioProjectRow> ProjectsOf(PortfolioDetail detail) =>
        detail.Projects.Where(row => Standing is { } standing ? row.Headline.IsCountedAs(standing) : IsCompletedShown || !row.IsCompletedDelivery).ToList();

    /// <summary>The nested portfolios of <paramref name="detail" /> that have a row: those with a project <see cref="Standing" /> counts, else every one.</summary>
    public IReadOnlyList<NestedPortfolioRow> PortfoliosOf(PortfolioDetail detail) =>
        detail.Portfolios.Where(row => Standing is not { } standing || row.Rollup.CountOf(standing) > 0).ToList();

    /// <summary>What moves a row to <paramref name="place" /> among the rows of <paramref name="detail" />: nested portfolios keep to the first rows, and projects to those after them.</summary>
    public MovePortfolioItemForm MoveTo(PortfolioDetail detail, ItemPlace place)
    {
        List<long> portfolios = PortfoliosOf(detail).Select(row => row.ItemId).ToList();
        bool isPortfolio = portfolios.Contains(place.ItemId);
        List<long> others = (isPortfolio ? portfolios : ProjectsOf(detail).Select(row => row.ItemId)).Where(id => id != place.ItemId).ToList();
        int among = Math.Max(0, place.Place - (isPortfolio ? 0 : portfolios.Count));
        return new MovePortfolioItemForm { PortfolioId = detail.Id, ItemId = place.ItemId, BeforeItemId = among < others.Count ? others[among] : null };
    }
}

/// <summary>Where the row of the item with <c>ItemId</c> goes, counted from 0 among the rows shown.</summary>
public readonly record struct ItemPlace(long ItemId, int Place);
