using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportLoadService(HasanaDbContext db, ICurrentPerson currentPerson, IImportProgress progress, IImportedWork imported, IPortfolioRows portfolioRows, IGoalRows goalRows, IVisibility visibility, IJobQueue jobs, TimeProvider clock) : IImportLoadService
{
    public async Task StartAsync(ImportLoadForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await db.RequireOpenImportAsync(cancellationToken);
            await RequireReadyAsync(form.Kind, cancellationToken);
            List<ProjectMapping> rows = await ChooseProjectsAsync(form, cancellationToken);
            if (rows.Any(row => row.TeamId is null))
                throw new RefusedException(Refusal.ImportProjectsHaveNoTeam);

            IReadOnlyList<PortfolioTeam> portfolios = await portfolioRows.ChooseAsync(form, cancellationToken);
            if (portfolios.Any(row => row.IsTeamMissing))
                throw new RefusedException(Refusal.ImportPortfoliosHaveNoTeam);

            IReadOnlyList<ChosenGoal> goals = await goalRows.ChooseAsync(form, portfolios, cancellationToken);
            if (goals.Any(goal => goal.IsTeamMissing))
                throw new RefusedException(Refusal.ImportGoalTeamsHaveNoTeam);

            await db.RequireTeamsInUseAsync(rows.Select(row => row.TeamId).Concat(portfolios.Where(row => !row.Portfolio.IsLeftOut).Select(row => row.TeamId)).Concat(goals.Select(goal => goal.TeamId)).OfType<long>(),
                cancellationToken);
            db.ImportLoads.RemoveRange(await db.ImportLoads.Where(load => !load.IsKept).ToListAsync(cancellationToken));
            ImportLoad load = new() { Kind = form.Kind, State = ImportLoadState.Running, StartedById = admin.Id, StartedAt = clock.GetUtcNow() };
            load.Projects.AddRange(rows.Select((row, index) => new ImportLoadProject { ProjectId = row.ProjectId, Position = index + 1 }));
            load.Portfolios.AddRange(portfolios.Select((row, index) => new ImportLoadPortfolio
            {
                PortfolioId = row.Portfolio.Id,
                TeamId = row.Portfolio.IsLeftOut ? null : row.TeamId,
                Position = index + 1,
            }));
            load.Goals.AddRange(goals.Select((goal, index) => new ImportLoadGoal { GoalId = goal.Goal.Id, TeamId = goal.TeamId, Position = index + 1 }));
            db.ImportLoads.Add(load);
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            await jobs.EnqueueAsync(new ImportSlice(load.Id, load.Slice), cancellationToken);
        });
    }

    public async Task<IReadOnlyList<string>> GetPortfoliosWithoutTeamAsync(ImportLoadForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return (await portfolioRows.ChooseAsync(form, cancellationToken)).Where(row => row.IsTeamMissing).Select(row => row.Portfolio.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<string>> GetGoalTeamsWithoutTeamAsync(ImportLoadForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        IReadOnlyList<ChosenGoal> goals = await goalRows.ChooseAsync(form, await portfolioRows.ChooseAsync(form, cancellationToken), cancellationToken);
        return goals.Where(goal => goal.IsTeamMissing).DistinctBy(goal => goal.Goal.GoalTeamId).Select(goal => goal.Goal.GoalTeam!.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<ImportReportView> GetReportAsync(ImportReportQuery query, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        List<ImportReportLoad> loads = await db.ImportLoads.AsNoTracking().Where(load => load.IsKept).OrderByDescending(load => load.Id)
            .Select(ImportReportLoad.FROM_LOAD).ToListAsync(cancellationToken);
        if ((loads.FirstOrDefault(load => load.Id == query.LoadId) ?? loads.FirstOrDefault()) is not { } shown)
            return ImportReportView.NONE;

        IQueryable<ImportReportEntry> entries = db.ImportReportEntries.AsNoTracking().Where(entry => entry.LoadId == shown.Id);
        ImportReportEntry? last = await entries.SingleOrDefaultAsync(entry => entry.Id == query.AfterId, cancellationToken);
        List<ImportReportEntry> page = await (last is null ? entries : entries.After(last)).Include(entry => entry.Project).InReportOrder().Take(ImportReportQuery.PAGE_SIZE).ToListAsync(cancellationToken);
        return ImportReportView.From(new ImportReportReadout(loads, shown, page, await entries.CountAsync(cancellationToken)) { Tasks = await ReadTasksAsync(shown.Id, page, cancellationToken) });
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        long? running = await db.ImportLoads.AsNoTracking().Running().Select(load => (long?)load.Id).FirstOrDefaultAsync(cancellationToken);
        if (running is { } loadId)
            await progress.EndAsync(loadId, ImportLoadState.Stopped, cancellationToken);
    }

    public async Task RemoveTrialAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await db.RequireOpenImportAsync(cancellationToken);
            await db.RefuseWhileLoadingAsync(cancellationToken);
            long trialId = await db.ImportLoads.AsNoTracking().Kept(ImportLoadKind.Trial).Select(load => (long?)load.Id)
                               .SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.NoTrial);
            await imported.RemoveAsync(new ImportRemoval(trialId), cancellationToken);
            await db.ImportLoads.Where(load => load.Id == trialId).ExecuteDeleteAsync(cancellationToken);
        });
    }

    /// <summary>The tasks that <paramref name="entries" /> of the load with the id <paramref name="loadId" /> are about, by the ids of the entries; of tasks made more than once, the one in the entry's project.</summary>
    private async Task<IReadOnlyDictionary<long, ImportReportTask>> ReadTasksAsync(long loadId, IReadOnlyList<ImportReportEntry> entries, CancellationToken cancellationToken)
    {
        string[] gids = entries.Select(entry => entry.SubjectGid).OfType<string>().Distinct().ToArray();
        if (gids.Length == 0)
            return new Dictionary<long, ImportReportTask>();

        var tasks = (await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.ImportLoadId == loadId && gids.Contains(task.AsanaGid)).OrderBy(task => task.Id)
            .Select(task => new { task.Id, task.Name, Gid = task.AsanaGid!, ProjectGid = task.Project.AsanaGid }).ToListAsync(cancellationToken)).ToLookup(task => task.Gid);
        var about = entries.Where(entry => entry.SubjectGid is not null)
            .Select(entry => new { entry.Id, Task = tasks[entry.SubjectGid!].OrderByDescending(task => task.ProjectGid == entry.SourceGid).FirstOrDefault() })
            .Where(entry => entry.Task is not null).ToList();
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(await visibility.GetScopeAsync(cancellationToken), about.Select(entry => entry.Task!.Id).Distinct().ToArray(), cancellationToken))
            .ToDictionary(page => page.Id, page => page.PageProjectId);
        return about.ToDictionary(entry => entry.Id, entry => ImportReportTask.Of(entry.Task!.Name, (entry.Task.Id, pages.GetValueOrDefault(entry.Task.Id))));
    }

    private async Task RequireReadyAsync(ImportLoadKind kind, CancellationToken cancellationToken)
    {
        AsanaImport import = await db.AsanaImports.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.AsanaNotReady);
        if (import.State == CrawlState.Running)
            throw new RefusedException(Refusal.CrawlRunning);

        await db.RefuseWhileLoadingAsync(cancellationToken);
        if (import.State != CrawlState.Finished)
            throw new RefusedException(Refusal.CrawlNotFinished);

        if (await db.ImportLoads.Kept(ImportLoadKind.Trial).AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.TrialLoaded);

        if (kind == ImportLoadKind.Bulk && await db.Tasks.AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.WorkspaceHasTasks);

        if (kind == ImportLoadKind.Project && !await db.ImportLoads.Kept(ImportLoadKind.Bulk).AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.BulkNotImported);
    }

    private async Task<List<ProjectMapping>> ChooseProjectsAsync(ImportLoadForm form, CancellationToken cancellationToken)
    {
        IQueryable<ProjectMapping> crawled = db.ProjectMappings.AsNoTracking().Crawled();
        if (form.Kind == ImportLoadKind.Bulk)
            return await OrderedAsync(crawled, cancellationToken);

        long[] ids = form.ProjectIds.Distinct().ToArray();
        if (ids.Length == 0 || (form.Kind == ImportLoadKind.Project && ids.Length != 1))
            throw new RefusedException(Refusal.NoImportProjects);

        List<ProjectMapping> rows = await OrderedAsync(crawled.Where(row => ids.Contains(row.ProjectId)), cancellationToken);
        if (rows.Count != ids.Length)
            throw new RefusedException(Refusal.UnknownAsanaProject);

        if (form.Kind == ImportLoadKind.Project && await db.ImportedProjectIds().ContainsAsync(ids[0], cancellationToken))
            throw new RefusedException(Refusal.ProjectImported);

        return rows;
    }

    private static Task<List<ProjectMapping>> OrderedAsync(IQueryable<ProjectMapping> rows, CancellationToken cancellationToken) =>
        rows.OrderBy(row => row.Project.Name).ThenBy(row => row.ProjectId).ToListAsync(cancellationToken);
}
