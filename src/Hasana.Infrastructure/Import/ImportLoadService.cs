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
            await RequireReadyAsync(form.Kind, cancellationToken);
            List<ProjectMapping> rows = await ChooseProjectsAsync(form, cancellationToken);
            if (rows.Any(row => row.TeamId is null))
                throw new RefusedException(Refusal.ImportProjectsHaveNoTeam);

            db.ImportLoads.RemoveRange(await db.ImportLoads.Where(load => load.State != ImportLoadState.Finished).ToListAsync(cancellationToken));
            ImportLoad load = new() { Kind = form.Kind, State = ImportLoadState.Running, StartedById = admin.Id, StartedAt = clock.GetUtcNow() };
            load.Projects.AddRange(rows.Select((row, index) => new ImportLoadProject { ProjectId = row.ProjectId, Position = index + 1 }));
            db.ImportLoads.Add(load);
            await db.SaveChangesAsync(cancellationToken);
            await jobs.EnqueueAsync(new ImportSlice(load.Id, load.Slice), cancellationToken);
        });
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        long? running = await db.ImportLoads.AsNoTracking().Where(load => load.State == ImportLoadState.Running).Select(load => (long?)load.Id).FirstOrDefaultAsync(cancellationToken);
        if (running is { } loadId)
            await progress.EndAsync(loadId, ImportLoadState.Stopped, cancellationToken);
    }

    public async Task RemoveTrialAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            if (await db.ImportLoads.AnyAsync(load => load.State == ImportLoadState.Running, cancellationToken))
                throw new RefusedException(Refusal.ImportRunning);

            ImportLoad trial = await db.ImportLoads.SingleOrDefaultAsync(load => load.Kind == ImportLoadKind.Trial && load.State == ImportLoadState.Finished, cancellationToken)
                               ?? throw new RefusedException(Refusal.NoTrial);
            await imported.RemoveAsync(new ImportRemoval(trial.Id), cancellationToken);
            db.ImportLoads.Remove(await db.ImportLoads.SingleAsync(load => load.Id == trial.Id, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    private async Task RequireReadyAsync(ImportLoadKind kind, CancellationToken cancellationToken)
    {
        AsanaImport import = await db.AsanaImports.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.AsanaNotReady);
        if (import.State == CrawlState.Running)
            throw new RefusedException(Refusal.CrawlRunning);

        if (await db.ImportLoads.AnyAsync(load => load.State == ImportLoadState.Running, cancellationToken))
            throw new RefusedException(Refusal.ImportRunning);

        if (import.State != CrawlState.Finished)
            throw new RefusedException(Refusal.CrawlNotFinished);

        if (await db.ImportLoads.AnyAsync(load => load.Kind == ImportLoadKind.Trial && load.State == ImportLoadState.Finished, cancellationToken))
            throw new RefusedException(Refusal.TrialLoaded);

        if (kind == ImportLoadKind.Bulk && await db.Tasks.AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.WorkspaceHasTasks);
    }

    private async Task<List<ProjectMapping>> ChooseProjectsAsync(ImportLoadForm form, CancellationToken cancellationToken)
    {
        IQueryable<ProjectMapping> crawled = db.ProjectMappings.AsNoTracking().Crawled();
        if (form.Kind == ImportLoadKind.Bulk)
            return await OrderedAsync(crawled, cancellationToken);

        long[] ids = form.ProjectIds.Distinct().ToArray();
        if (ids.Length == 0)
            throw new RefusedException(Refusal.NoImportProjects);

        List<ProjectMapping> rows = await OrderedAsync(crawled.Where(row => ids.Contains(row.ProjectId)), cancellationToken);
        return rows.Count == ids.Length ? rows : throw new RefusedException(Refusal.UnknownAsanaProject);
    }

    private static Task<List<ProjectMapping>> OrderedAsync(IQueryable<ProjectMapping> rows, CancellationToken cancellationToken) =>
        rows.OrderBy(row => row.Project.Name).ThenBy(row => row.ProjectId).ToListAsync(cancellationToken);
}
