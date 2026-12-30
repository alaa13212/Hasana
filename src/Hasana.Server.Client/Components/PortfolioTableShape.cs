using Hasana.Application.Portfolios;
using Hasana.Domain.Extensions;
using Hasana.Domain.Portfolios;

namespace Hasana.Server.Client.Components;

/// <summary>What every row of a portfolio's table follows, those opened in place included: the columns and Portfolio fields shown, whether completed Delivery projects are listed, and what the portfolio's own items are grouped by.</summary>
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

    /// <summary>The Dropdown field the portfolio's own items are grouped by; null for no grouping.</summary>
    public PortfolioFieldSummary? GroupField { get; init; }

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

    /// <summary>
    ///     The groups the rows of <paramref name="detail" /> stand in, in the order of the options of <see cref="GroupField" />, with the items that have none of them last and named
    ///     <paramref name="noValue" />; null when nothing is grouped by or no item has a row.
    /// </summary>
    public IReadOnlyList<PortfolioItemGroup>? GroupsOf(PortfolioDetail detail, string noValue)
    {
        if (GroupField is not { } field)
            return null;

        ILookup<string, NestedPortfolioRow> portfolios = PortfoliosOf(detail).ToLookup(KeyOf);
        ILookup<string, PortfolioProjectRow> projects = ProjectsOf(detail).ToLookup(KeyOf);
        List<PortfolioItemGroup> groups = field.Options.Select(option => new PortfolioItemGroup(option.Id.ToInvariantString(), option.Name, true, [], []))
            .Append(new PortfolioItemGroup(PortfolioItemGroup.NONE_KEY, noValue, false, [], []))
            .Select(empty => empty with { Portfolios = portfolios[empty.Key].ToList(), Projects = projects[empty.Key].ToList() })
            .Where(group => group.Count > 0).ToList();
        return groups.Count > 0 ? groups : null;
    }

    /// <summary>The key of the group the item of <paramref name="detail" /> listed by <paramref name="itemId" /> stands in; null when nothing is grouped by or the portfolio no longer lists it.</summary>
    public string? GroupKeyOf(PortfolioDetail detail, long itemId) =>
        GroupField is not null && detail.Portfolios.Concat<IPortfolioRow>(detail.Projects).FirstOrDefault(row => row.ItemId == itemId) is { } item ? KeyOf(item) : null;

    /// <summary>
    ///     What moves a row to <paramref name="place" /> among the rows of <paramref name="detail" />, or among those of its group: nested portfolios keep to the first rows, and projects to those
    ///     after them.
    /// </summary>
    public MovePortfolioItemForm MoveTo(PortfolioDetail detail, ItemPlace place)
    {
        string? group = GroupKeyOf(detail, place.ItemId);
        List<long> portfolios = RowsIn(group, PortfoliosOf(detail));
        bool isPortfolio = portfolios.Contains(place.ItemId);
        List<long> others = (isPortfolio ? portfolios : RowsIn(group, ProjectsOf(detail))).Where(id => id != place.ItemId).ToList();
        int among = Math.Max(0, place.Place - (isPortfolio ? 0 : portfolios.Count));
        long? before = among < others.Count ? others[among]
            : group is null ? null
            : ItemAfter(isPortfolio ? detail.Portfolios : detail.Projects, new ItemNeighbour(place.ItemId, others.Count > 0 ? others[^1] : place.ItemId));
        return new MovePortfolioItemForm { PortfolioId = detail.Id, ItemId = place.ItemId, BeforeItemId = before };
    }

    /// <summary>The item that follows a neighbour in <paramref name="rows" /> once the moved item is taken out; null when none does.</summary>
    private static long? ItemAfter(IReadOnlyList<IPortfolioRow> rows, ItemNeighbour neighbour) =>
        rows.Select(row => row.ItemId).SkipWhile(id => id != neighbour.NeighbourId).Skip(1).Where(id => id > 0 && id != neighbour.MovedId).Select(id => (long?)id).FirstOrDefault();

    /// <summary>The ids of the <paramref name="rows" /> in the group with <paramref name="key" />, or of all of them when it is null.</summary>
    private List<long> RowsIn(string? key, IEnumerable<IPortfolioRow> rows) => rows.Where(row => key is null || KeyOf(row) == key).Select(row => row.ItemId).ToList();

    private string KeyOf(IPortfolioRow row) =>
        row.Values.FirstOrDefault(value => value.FieldId == GroupField!.Id)?.OptionId is { } optionId && GroupField!.Options.Any(option => option.Id == optionId)
            ? optionId.ToInvariantString()
            : PortfolioItemGroup.NONE_KEY;

    /// <summary>An item that moves and the one it goes right after.</summary>
    private readonly record struct ItemNeighbour(long MovedId, long NeighbourId);
}

/// <summary>Where the row of the item with <c>ItemId</c> goes, counted from 0 among the rows shown, or among those of its group.</summary>
public readonly record struct ItemPlace(long ItemId, int Place);
