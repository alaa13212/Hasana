using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Import;

/// <summary>Loads the Raw crawl into Hasana, as a trial that can be removed or as the one bulk import; every call refuses anyone but a workspace admin.</summary>
[RemoteService]
public interface IImportLoadService
{
    /// <summary>
    ///     Starts a load; refuses with <see cref="Refusal.CrawlNotFinished" /> until a crawl has finished, <see cref="Refusal.CrawlRunning" /> or <see cref="Refusal.ImportRunning" /> while one runs,
    ///     <see cref="Refusal.TrialLoaded" /> while a trial remains, <see cref="Refusal.WorkspaceHasTasks" /> for a bulk import into a workspace with tasks,
    ///     <see cref="Refusal.NoImportProjects" /> and <see cref="Refusal.UnknownAsanaProject" /> for a trial of no crawled project, and <see cref="Refusal.ImportProjectsHaveNoTeam" /> while a project it loads has no team.
    /// </summary>
    Task StartAsync(ImportLoadForm form, CancellationToken cancellationToken);

    /// <summary>Stops the running load and removes everything it added.</summary>
    Task StopAsync(CancellationToken cancellationToken);

    /// <summary>Removes the trial and everything it added; refuses with <see cref="Refusal.ImportRunning" /> while it runs and <see cref="Refusal.NoTrial" /> when none remains.</summary>
    Task RemoveTrialAsync(CancellationToken cancellationToken);
}
