using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Import;

/// <summary>Loads the Raw crawl into Hasana, as a trial that can be removed, as the one bulk import, both with their portfolios and goals, or later, one project at a time; every call refuses anyone but a workspace admin.</summary>
[RemoteService]
public interface IImportLoadService
{
    /// <summary>
    ///     Starts a load; refuses with <see cref="Refusal.CrawlNotFinished" />, <see cref="Refusal.CrawlRunning" />, <see cref="Refusal.ImportRunning" />, <see cref="Refusal.TrialLoaded" />,
    ///     <see cref="Refusal.WorkspaceHasTasks" /> for a bulk import into a workspace with tasks, <see cref="Refusal.NoImportProjects" />, <see cref="Refusal.UnknownAsanaProject" />,
    ///     <see cref="Refusal.ImportProjectsHaveNoTeam" />, <see cref="Refusal.ImportPortfoliosHaveNoTeam" />, <see cref="Refusal.ImportGoalTeamsHaveNoTeam" />, <see cref="Refusal.BulkNotImported" />, <see cref="Refusal.ProjectImported" /> and <see cref="Refusal.ImportClosed" />.
    /// </summary>
    Task StartAsync(ImportLoadForm form, CancellationToken cancellationToken);

    /// <summary>The names of the portfolios that <paramref name="form" /> would bring in and that have no team, for which it is refused.</summary>
    Task<IReadOnlyList<string>> GetPortfoliosWithoutTeamAsync(ImportLoadForm form, CancellationToken cancellationToken);

    /// <summary>The names of the Goal team rows with no team whose goals <paramref name="form" /> would bring in, for which it is refused.</summary>
    Task<IReadOnlyList<string>> GetGoalTeamsWithoutTeamAsync(ImportLoadForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     The Import report of the load asked for among those whose work stays in Hasana, else of the latest of them, with the entries that follow the one asked after, else the first;
    ///     <see cref="ImportReportView.NONE" /> while no load's work stays.
    /// </summary>
    Task<ImportReportView> GetReportAsync(ImportReportQuery query, CancellationToken cancellationToken);

    /// <summary>Stops the running load and removes everything it added.</summary>
    Task StopAsync(CancellationToken cancellationToken);

    /// <summary>Removes the trial and everything it added; refuses with <see cref="Refusal.ImportRunning" /> while it runs and <see cref="Refusal.NoTrial" /> when none remains.</summary>
    Task RemoveTrialAsync(CancellationToken cancellationToken);
}
