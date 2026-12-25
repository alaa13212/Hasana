namespace Hasana.Application.Reports;

/// <summary>A Report's figures by one grouping. A task with two Tags counts in the row of each, so rows may add up to more than the whole Report.</summary>
/// <param name="Groupings">The groupings that fit the Report, the one it starts with first.</param>
public sealed record ReportBreakdown(ReportGroupBy By, IReadOnlyList<ReportRow> Rows, IReadOnlyList<ReportGroupBy> Groupings)
{
    /// <summary>The breakdown into <paramref name="rows" />, those of the grouping <paramref name="choice" /> shows.</summary>
    public static ReportBreakdown From(GroupingChoice choice, IReadOnlyList<ReportRow> rows) => new(choice.By, rows, choice.Groupings);
}
