using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Changes;

internal sealed class ImportedWork(HasanaDbContext db, IJobQueue jobs) : IImportedWork
{
    public Task AddAsync(long loadId, IReadOnlyList<object> rows, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        db.ChangeTracker.Clear();
        if (!await db.ImportLoads.AnyAsync(load => load.Id == loadId && load.State == ImportLoadState.Running, cancellationToken))
            throw new ImportEndedException();

        db.AddRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    });

    public async Task RemoveAsync(ImportRemoval removal, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        long loadId = removal.LoadId;
        string? gid = removal.AsanaProjectGid;
        IQueryable<long> projectIds = db.Projects.IgnoreQueryFilters().Where(project => project.ImportLoadId == loadId && (gid == null || project.AsanaGid == gid)).Select(project => project.Id);
        IQueryable<TaskItem> tasks = db.Tasks.IgnoreQueryFilters().Where(task => task.ImportLoadId == loadId && (gid == null || projectIds.Contains(task.ProjectId)));
        string[] keys = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.StorageKey != null && tasks.Any(task => task.Id == attachment.TaskId))
            .Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            while (await tasks.Where(task => !db.Tasks.IgnoreQueryFilters().Any(child => child.ParentId == task.Id)).ExecuteDeleteAsync(cancellationToken) > 0)
            {
            }

            await db.Projects.IgnoreQueryFilters().Where(project => project.ImportLoadId == loadId && (gid == null || project.AsanaGid == gid)).ExecuteDeleteAsync(cancellationToken);
            if (gid is null)
                await db.Tags.Where(tag => tag.ImportLoadId == loadId).ExecuteDeleteAsync(cancellationToken);

            foreach (string key in keys)
                await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
        });
    }
}
