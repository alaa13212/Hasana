namespace Hasana.Application.Import;

/// <summary>The import from Asana as its page shows it: the saved token, the picked workspace, its projects and the crawl.</summary>
public sealed record AsanaImportView(SavedAsanaToken? Token, AsanaWorkspace? Workspace, IReadOnlyList<AsanaProjectView> Projects, CrawlView Crawl);
