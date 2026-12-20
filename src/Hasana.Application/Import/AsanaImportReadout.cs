using Hasana.Application.Refusals;

namespace Hasana.Application.Import;

/// <summary>
///     What is read beside the import from Asana to show its page, as <see cref="AsanaImportView" /> describes each part.
/// </summary>
public readonly record struct AsanaImportReadout(
    CrawlView Crawl,
    IReadOnlyList<AsanaProjectView> Projects,
    ImportLoadView? Load,
    bool HasBulkImport,
    Refusal? CloseRefusal,
    bool HasTasks);
