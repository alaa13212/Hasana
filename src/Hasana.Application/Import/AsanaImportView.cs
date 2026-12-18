namespace Hasana.Application.Import;

/// <summary>The import from Asana as its page shows it: the saved token, the picked workspace, its projects and the crawl.</summary>
public sealed record AsanaImportView(SavedAsanaToken? Token, AsanaWorkspace? Workspace, IReadOnlyList<AsanaProjectView> Projects, CrawlView Crawl)
{
    /// <summary>The latest load into Hasana; null before there is one.</summary>
    public ImportLoadView? Load { get; init; }

    /// <summary>Whether the workspace has tasks, which a bulk import runs only without.</summary>
    public bool HasTasks { get; init; }
}
