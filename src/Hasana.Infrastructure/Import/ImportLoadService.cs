using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportLoadService(HasanaDbContext db, ICurrentPerson currentPerson, IImportProgress progress, IImportedWork imported, IJobQueue jobs, TimeProvider clock) : IImportLoadService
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

            db.ImportLoads.RemoveRange(await db.ImportLoads.Where(load => !load.IsKept).ToListAsync(cancellationToken));
            ImportLoad load = new() { Kind = form.Kind, State = ImportLoadState.Running, StartedById = admin.Id, StartedAt = clock.GetUtcNow() };
            load.Projects.AddRange(rows.Select((row, index) => new ImportLoadProject { ProjectId = row.ProjectId, Position = index + 1 }));
            db.ImportLoads.Add(load);
            await db.SaveChangesAsync(cancellationToken);
            await jobs.EnqueueAsync(new ImportSlice(load.Id, load.Slice), cancellationToken);
        });
    }

    public async Task<ImportReportView> GetReportAsync(ImportReportQuery query, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        List<ImportReportLoad> loads = await db.ImportLoads.AsNoTracking().Where(load => load.IsKept).OrderByDescending(load => load.Id)
            .Select(ImportReportLoad.FROM_LOAD).ToListAsync(cancellationToken);
        if ((loads.FirstOrDefault(load => load.Id == query.LoadId) ?? loads.FirstOrDefault()) is not { } shown)
            return ImportReportView.NONE;

        IQueryable<ImportReportEntry> entries = db.ImportReportEntries.AsNoTracking().Where(entry => entry.LoadId == shown.Id);
        List<ImportReportEntry> page = await entries.OrderBy(entry => entry.SourceName).ThenBy(entry => entry.SourceGid).ThenBy(entry => entry.Kind).ThenBy(entry => entry.Date).ThenBy(entry => entry.Id)
            .Take(Math.Clamp(query.Pages, 1, ImportReportQuery.MAX_PAGES) * ImportReportQuery.PAGE_SIZE).ToListAsync(cancellationToken);
        return ImportReportView.From(new ImportReportReadout(loads, shown, page, await entries.CountAsync(cancellationToken)));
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
            if (await db.ImportLoads.Running().AnyAsync(cancellationToken))
                throw new RefusedException(Refusal.ImportRunning);

            long trialId = await db.ImportLoads.AsNoTracking().Kept(ImportLoadKind.Trial).Select(load => (long?)load.Id)
                               .SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.NoTrial);
            await imported.RemoveAsync(new ImportRemoval(trialId), cancellationToken);
            await db.ImportLoads.Where(load => load.Id == trialId).ExecuteDeleteAsync(cancellationToken);
        });
    }

    private async Task RequireReadyAsync(ImportLoadKind kind, CancellationToken cancellationToken)
    {
        AsanaImport import = await db.AsanaImports.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.AsanaNotReady);
        if (import.State == CrawlState.Running)
            throw new RefusedException(Refusal.CrawlRunning);

        if (await db.ImportLoads.Running().AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.ImportRunning);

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
