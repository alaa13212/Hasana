namespace Hasana.Application.Reports;

/// <summary>The figures of one row of a grouped Report.</summary>
/// <param name="Name">The name of the team, project, Tag or field value; null for any other row.</param>
public sealed record ReportRow(ReportRowKey Key, string? Name, CycleFigures Tasks, ReviewFigures Reviews)
{
    /// <summary>The row of <paramref name="group" />, with the asks waiting counted at <paramref name="moment" />.</summary>
    public static ReportRow From(ReportGroup group, ReportMoment moment) =>
        new(group.Key, group.Name, CycleFigures.From(group.Tasks), ReviewFigures.From(group.Reviews, moment));

    /// <summary>The rows of <paramref name="groups" />: the named ones by how many tasks were completed and by name, then those with none, then the private ones.</summary>
    public static IReadOnlyList<ReportRow> ListOf(IEnumerable<ReportGroup> groups, ReportMoment moment) => groups
        .Select(group => From(group, moment))
        .OrderBy(row => row.Key.Kind)
        .ThenByDescending(row => row.Tasks.Completed)
        .ThenBy(row => row.Name, StringComparer.InvariantCultureIgnoreCase)
        .ThenBy(row => row.Key.TypeAndKind?.TypeName, StringComparer.InvariantCultureIgnoreCase)
        .ThenBy(row => row.Key.TypeAndKind?.KindName, StringComparer.InvariantCultureIgnoreCase)
        .ThenBy(row => row.Key.Id)
        .ToList();
}
