namespace Hasana.Application.Import;

/// <summary>Whose Import report to read, and how much of it: the first pages of <see cref="PAGE_SIZE" /> entries.</summary>
public sealed class ImportReportQuery
{
    /// <summary>How many entries a page holds.</summary>
    public const int PAGE_SIZE = 50;

    /// <summary>The most pages one read gives.</summary>
    public const int MAX_PAGES = 200;

    /// <summary>The id of the load whose report is read; null for the latest load.</summary>
    public long? LoadId { get; set; }

    /// <summary>How many pages of entries to read; at least 1.</summary>
    public int Pages { get; set; } = 1;
}
