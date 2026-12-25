namespace Hasana.Application.Reports;

/// <summary>The grouping a Report's table is shown by, and all that fit the Report, the one it starts with first.</summary>
public readonly record struct GroupingChoice(ReportGroupBy By, IReadOnlyList<ReportGroupBy> Groupings)
{
    /// <summary>The choice of <paramref name="picked" /> among <paramref name="groupings" />, or of the first when it is null or does not fit.</summary>
    public static GroupingChoice From(IReadOnlyList<ReportGroupBy> groupings, ReportGroupBy? picked) =>
        new(groupings.Where(offered => offered.Folded == picked?.Folded).DefaultIfEmpty(groupings[0]).First(), groupings);
}
