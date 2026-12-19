using Hasana.Application.Refusals;

namespace Hasana.Application.Import;

/// <summary>The import from Asana as its page shows it: the saved token, the picked workspace, its projects and the crawl.</summary>
public sealed record AsanaImportView(SavedAsanaToken? Token, AsanaWorkspace? Workspace, IReadOnlyList<AsanaProjectView> Projects, CrawlView Crawl)
{
    /// <summary>The latest load into Hasana; null before there is one.</summary>
    public ImportLoadView? Load { get; init; }

    /// <summary>Whether the bulk import has run, after which a crawled project not yet imported is imported on its own.</summary>
    public bool HasBulkImport { get; init; }

    /// <summary>When a workspace admin closed the import; null while it is open.</summary>
    public DateTimeOffset? ClosedAt { get; init; }

    /// <summary>Whether the import was closed, which leaves the page read only.</summary>
    public bool IsClosed => ClosedAt is not null;

    /// <summary>What keeps an open import from closing now; null when it can close.</summary>
    public Refusal? CloseRefusal { get; init; }

    /// <summary>Whether the workspace has tasks, which a bulk import runs only without.</summary>
    public bool HasTasks { get; init; }
}
