using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>What is read to show the Import report of <paramref name="Load" />, one of <paramref name="Loads" />: some of its entries, of which there are <paramref name="Count" />.</summary>
public readonly record struct ImportReportReadout(IReadOnlyList<ImportReportLoad> Loads, ImportReportLoad Load, IReadOnlyList<ImportReportEntry> Entries, int Count)
{
    /// <summary>The tasks the entries are about, by the ids of the entries.</summary>
    public required IReadOnlyDictionary<long, ImportReportTask> Tasks { get; init; }
}
