using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Import;

/// <summary>The import from Asana: its token and its crawl; every call refuses anyone but a workspace admin.</summary>
[RemoteService]
public interface IAsanaImportService
{
    /// <summary>The saved token, the picked workspace and its projects, and how the crawl stands.</summary>
    Task<AsanaImportView> GetAsync(CancellationToken cancellationToken);

    /// <summary>The Asana workspaces the saved token can see.</summary>
    Task<IReadOnlyList<AsanaWorkspace>> GetWorkspacesAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the token in place of any saved before; refuses with <see cref="Refusal.AsanaTokenRefused" />,
    ///     <see cref="Refusal.AsanaUnreachable" />, or <see cref="Refusal.AsanaWorkspaceUnseen" /> when it cannot see the picked workspace whose crawl runs or
    ///     whose data is kept; a workspace it cannot see is otherwise unpicked.
    /// </summary>
    Task<AsanaImportView> SaveTokenAsync(AsanaTokenForm form, CancellationToken cancellationToken);

    /// <summary>Picks the workspace to crawl and lists its projects; refuses with <see cref="Refusal.RawCrawlHeld" /> while another workspace's data is kept.</summary>
    Task<AsanaImportView> ChooseWorkspaceAsync(AsanaWorkspaceChoice choice, CancellationToken cancellationToken);

    /// <summary>Ticks or unticks a project for the crawl.</summary>
    Task<AsanaImportView> IncludeProjectAsync(AsanaProjectChoice choice, CancellationToken cancellationToken);

    /// <summary>Starts the crawl, or resumes a stopped or failed one; refuses with <see cref="Refusal.CrawlRunning" /> while one runs.</summary>
    Task<AsanaImportView> StartCrawlAsync(CancellationToken cancellationToken);

    /// <summary>Stops the running crawl.</summary>
    Task<AsanaImportView> StopCrawlAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Closes the import for good: the token is deleted and everything but downloading and deleting the Raw crawl turns read only. Refuses with <see cref="Refusal.CrawlRunning" /> or
    ///     <see cref="Refusal.ImportRunning" /> while one runs, <see cref="Refusal.TrialLoaded" /> while a trial remains and <see cref="Refusal.ImportClosed" /> once closed.
    /// </summary>
    Task<AsanaImportView> CloseImportAsync(CancellationToken cancellationToken);

    /// <summary>Deletes the Raw crawl of one project, or all of it; refuses with <see cref="Refusal.CrawlRunning" /> while a crawl runs.</summary>
    Task<AsanaImportView> DeleteRawCrawlAsync(RawCrawlDeletion deletion, CancellationToken cancellationToken);
}
