using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportProgress(HasanaDbContext db, IImportedWork imported, IImportStatusUpdates statusUpdates, IImportPhotos photos, IJobQueue jobs, INoticeProducer notices, TimeProvider clock) : IImportProgress
{
    public async Task<ImportStep?> NextAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        ImportLoad? load = await db.ImportLoads.AsNoTracking().Running().SingleOrDefaultAsync(row => row.Id == job.LoadId && row.Slice == job.Number, cancellationToken);
        if (load is null)
            return null;

        if (await db.ImportLoadProjects.Where(project => project.LoadId == load.Id && !project.IsDone).OrderBy(project => project.Position)
                .Select(project => (long?)project.ProjectId).FirstOrDefaultAsync(cancellationToken) is { } projectId)
            return StepOf(ImportStepKind.Project, projectId);

        if (!load.IsJoined)
            return StepOf(ImportStepKind.Join);

        if (await db.ImportLoadPortfolios.Where(portfolio => portfolio.LoadId == load.Id && !portfolio.IsDone).OrderBy(portfolio => portfolio.Position)
                .Select(portfolio => (long?)portfolio.PortfolioId).FirstOrDefaultAsync(cancellationToken) is { } portfolioId)
            return StepOf(ImportStepKind.Portfolio, portfolioId);

        return await db.ImportLoadGoals.Where(goal => goal.LoadId == load.Id && !goal.IsDone).OrderBy(goal => goal.Position)
            .Select(goal => (long?)goal.GoalId).FirstOrDefaultAsync(cancellationToken) is { } goalId
            ? StepOf(ImportStepKind.Goal, goalId)
            : StepOf(ImportStepKind.Link);

        ImportStep StepOf(ImportStepKind kind, long sourceId = 0) => new(load.Id, load.Slice, kind) { StarterId = load.StartedById, SourceId = sourceId };
    }

    public Task DoneAsync(ImportStep step, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        db.ChangeTracker.Clear();
        ImportLoad? load = await db.ImportLoads.Running().SingleOrDefaultAsync(row => row.Id == step.LoadId && row.Slice == step.Slice, cancellationToken);
        if (load is null)
            throw new ImportEndedException();

        switch (step.Kind)
        {
            case ImportStepKind.Project:
                (await db.ImportLoadProjects.SingleAsync(row => row.LoadId == load.Id && row.ProjectId == step.SourceId, cancellationToken)).IsDone = true;
                break;
            case ImportStepKind.Join:
                load.IsJoined = true;
                break;
            case ImportStepKind.Portfolio:
                (await db.ImportLoadPortfolios.SingleAsync(row => row.LoadId == load.Id && row.PortfolioId == step.SourceId, cancellationToken)).IsDone = true;
                break;
            case ImportStepKind.Goal:
                (await db.ImportLoadGoals.SingleAsync(row => row.LoadId == load.Id && row.GoalId == step.SourceId, cancellationToken)).IsDone = true;
                break;
        }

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
            await statusUpdates.ReportLeftOutAsync(loadId, cancellationToken);

        load.Slice++;
        if (state != ImportLoadState.Stopped)
            await notices.ProduceImportEndedAsync(new ImportEnding(state == ImportLoadState.Finished ? NoticeKind.ImportFinished : NoticeKind.ImportFailed, load.StartedById), cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await photos.BringInAsync(cancellationToken);
    });

    public async Task<bool> FailAsync(ImportStep step, CancellationToken cancellationToken)
    {
        bool hasEnded = false;
        await db.ChangeHoldingImportAsync(async () =>
        {
            db.ChangeTracker.Clear();
            ImportLoad load = await db.ImportLoads.Running().SingleOrDefaultAsync(row => row.Id == step.LoadId, cancellationToken) ?? throw new ImportEndedException();
            hasEnded = step.Kind switch
            {
                ImportStepKind.Join => ++load.JoinFailures >= IImportProgress.STEP_TRIES,
                ImportStepKind.Link => ++load.LinkFailures >= IImportProgress.STEP_TRIES,
                _ => true,
            };
            if (hasEnded && step.Kind == ImportStepKind.Link)
            {
                load.FailKeeping(clock.GetUtcNow());
                await statusUpdates.ReportLeftOutAsync(load.Id, cancellationToken);
                load.Slice++;
                await notices.ProduceImportEndedAsync(new ImportEnding(NoticeKind.ImportLinksFailed, load.StartedById), cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            if (!hasEnded)
                return;

            if (step.Kind == ImportStepKind.Link)
                await photos.BringInAsync(cancellationToken);
            else
                await EndAsync(step.LoadId, ImportLoadState.Failed, cancellationToken);
        });
        return hasEnded;
    }
}
