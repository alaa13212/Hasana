namespace Hasana.Application.Import;

/// <summary>Whose Import report to read, and where to go on: at most <see cref="PAGE_SIZE" /> entries are read.</summary>
public sealed class ImportReportQuery
{
    /// <summary>The most entries one read gives.</summary>
    public const int PAGE_SIZE = 50;

    /// <summary>The id of the load whose report is read; null for the latest load.</summary>
    public long? LoadId { get; set; }

    /// <summary>The id of the entry the read goes on after; null, or an entry of another load's report, to read from the first.</summary>
    public long? AfterId { get; set; }
}
