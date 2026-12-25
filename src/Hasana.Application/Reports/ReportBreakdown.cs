namespace Hasana.Application.Reports;

/// <summary>A Report's figures by one grouping. A task with two Tags counts in the row of each, so rows may add up to more than the whole Report.</summary>
/// <param name="Groupings">The groupings that fit the Report, the one it starts with first.</param>
public sealed record ReportBreakdown(ReportGroupBy By, IReadOnlyList<ReportRow> Rows, IReadOnlyList<ReportGroupBy> Groupings);
