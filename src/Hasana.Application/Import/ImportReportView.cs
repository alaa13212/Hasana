namespace Hasana.Application.Import;

/// <summary>
///     An Import report as its page shows it: the loads that left one, latest first, the one shown, and some of its entries in order, by the project, portfolio, goal or project template they are about, of which there are
///     <paramref name="Count" />.
/// </summary>
public sealed record ImportReportView(IReadOnlyList<ImportReportLoad> Loads, ImportReportLoad? Load, IReadOnlyList<ImportReportRow> Entries, int Count)
{
    /// <summary>No report: no load's work stays in Hasana.</summary>
    public static readonly ImportReportView NONE = new([], null, [], 0);

    /// <summary>This report going on with the entries of <paramref name="next" /> it does not hold yet; <paramref name="next" /> alone when that is the report of another load.</summary>
    public ImportReportView ContinuedBy(ImportReportView next) =>
        Load?.Id == next.Load?.Id ? next with { Entries = [.. Entries, .. next.Entries.ExceptBy(Entries.Select(entry => entry.Id), entry => entry.Id)] } : next;

    /// <summary>The report of what <paramref name="readout" /> read.</summary>
    public static ImportReportView From(ImportReportReadout readout) =>
        new(readout.Loads, readout.Load, readout.Entries.Select(entry => ImportReportRow.From(entry, readout.Tasks.GetValueOrDefault(entry.Id))).ToList(), readout.Count);
}
