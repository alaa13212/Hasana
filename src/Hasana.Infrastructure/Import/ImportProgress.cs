using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportProgress(HasanaDbContext db, IImportedWork imported, IJobQueue jobs, INoticeProducer notices, TimeProvider clock) : IImportProgress
{
    public async Task<ImportStep?> NextAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        ImportLoad? load = await db.ImportLoads.AsNoTracking().Running().SingleOrDefaultAsync(row => row.Id == job.LoadId && row.Slice == job.Number, cancellationToken);
        if (load is null)
            return null;

        long? next = await db.ImportLoadProjects.Where(project => project.LoadId == load.Id && !project.IsDone).OrderBy(project => project.Position)
            .Select(project => (long?)project.ProjectId).FirstOrDefaultAsync(cancellationToken);
        return new ImportStep(load.Id, load.Slice, load.StartedById, next);
    }

    public Task DoneAsync(ImportStep step, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        db.ChangeTracker.Clear();
        ImportLoad? load = await db.ImportLoads.Running().SingleOrDefaultAsync(row => row.Id == step.LoadId && row.Slice == step.Slice, cancellationToken);
        if (load is null)
            throw new ImportEndedException();

        ImportLoadProject project = await db.ImportLoadProjects.SingleAsync(row => row.LoadId == load.Id && row.ProjectId == step.AsanaProjectId, cancellationToken);
        project.IsDone = true;
        load.Slice++;
        await jobs.EnqueueAsync(new ImportSlice(load.Id, load.Slice), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    });

    public Task EndAsync(long loadId, ImportLoadState state, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        db.ChangeTracker.Clear();
        if (!await db.ImportLoads.Running().AnyAsync(row => row.Id == loadId, cancellationToken))
            return;

        if (state != ImportLoadState.Finished)
            await imported.RemoveAsync(new ImportRemoval(loadId), cancellationToken);

        ImportLoad load = await db.ImportLoads.SingleAsync(row => row.Id == loadId, cancellationToken);
        load.End(state, clock.GetUtcNow());
        if (state == ImportLoadState.Finished)
            await ReportLeftOutCommentsAsync(loadId, cancellationToken);

        load.Slice++;
        if (state != ImportLoadState.Stopped)
            await notices.ProduceImportEndedAsync(new ImportEnding(state == ImportLoadState.Finished ? NoticeKind.ImportFinished : NoticeKind.ImportFailed, load.StartedById), cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
    });

    public async Task<bool> FailLinkingAsync(long loadId, CancellationToken cancellationToken)
    {
        bool hasEnded = false;
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            ImportLoad load = await db.ImportLoads.Running().SingleOrDefaultAsync(row => row.Id == loadId, cancellationToken) ?? throw new ImportEndedException();
            load.LinkFailures++;
            hasEnded = load.LinkFailures >= IImportProgress.LINK_TRIES;
            if (hasEnded)
            {
                load.FailKeeping(clock.GetUtcNow());
                await ReportLeftOutCommentsAsync(loadId, cancellationToken);
                load.Slice++;
                await notices.ProduceImportEndedAsync(new ImportEnding(NoticeKind.ImportLinksFailed, load.StartedById), cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
        });
        return hasEnded;
    }

    /// <summary>Has the report of the load, which ends and stays, say once that the comments on the status updates it brought in were left out.</summary>
    private async Task ReportLeftOutCommentsAsync(long loadId, CancellationToken cancellationToken)
    {
        if (!await db.StatusUpdates.IgnoreQueryFilters().AnyAsync(update => update.IsImported && update.Project.ImportLoadId == loadId, cancellationToken))
            return;

        ImportReport report = new(ImportSource.OfWhole(loadId));
        report.Add(new ReportedLoss(ImportReportKind.StatusUpdateCommentsLeftOut));
        db.ImportReportEntries.AddRange(report.Entries);
    }
}
