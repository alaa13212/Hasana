using Hasana.Application.Refusals;
using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>The import from Asana as its page shows it: the saved token, the picked workspace, its projects and the crawl.</summary>
public sealed record AsanaImportView(SavedAsanaToken? Token, AsanaWorkspace? Workspace, IReadOnlyList<AsanaProjectView> Projects, CrawlView Crawl)
{
    /// <summary>The import before a token is saved.</summary>
    public static AsanaImportView NotStarted { get; } = new(null, null, [], CrawlView.NOT_STARTED);

    /// <summary>The latest load into Hasana; null before there is one.</summary>
    public ImportLoadView? Load { get; init; }

    /// <summary>Whether a load runs.</summary>
    public bool IsLoading => Load?.State == ImportLoadState.Running;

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

    /// <summary>The view of <paramref name="import" />, which needs who saved the token loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static AsanaImportView From(AsanaImport import, AsanaImportReadout readout) =>
        new(import.IsClosed ? null : SavedAsanaToken.From(import), AsanaWorkspace.From(import), readout.Projects, readout.Crawl)
        {
            ClosedAt = import.ClosedAt,
            Load = readout.Load,
            HasBulkImport = readout.HasBulkImport,
            CloseRefusal = readout.CloseRefusal,
            HasTasks = readout.HasTasks,
        };
}
