namespace Hasana.Application.Import;

/// <summary>
///     An Import report as its page shows it: the loads that left one, latest first, the one shown, and the first of its entries, project by project, of which there are
///     <paramref name="Count" />.
/// </summary>
public sealed record ImportReportView(IReadOnlyList<ImportReportLoad> Loads, ImportReportLoad? Load, IReadOnlyList<ImportReportRow> Entries, int Count)
{
    /// <summary>No report: no load's work stays in Hasana.</summary>
    public static readonly ImportReportView NONE = new([], null, [], 0);

    /// <summary>The report of what <paramref name="readout" /> read.</summary>
    public static ImportReportView From(ImportReportReadout readout) =>
        new(readout.Loads, readout.Load, readout.Entries.Select(ImportReportRow.From).ToList(), readout.Count);
}
