using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Import;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Changes;

internal sealed class ImportedWork(HasanaDbContext db, IJobQueue jobs, ILiveReach reach, IRuleTriggers triggers) : IImportedWork
{
    /// <summary>How many files are queued for release at once.</summary>
    private const int FILES_PER_PAGE = 500;

    public Task AddAsync(ImportAddition addition, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        triggers.StartNone();
        db.ChangeTracker.Clear();
        if (!await db.ImportLoads.Running().AnyAsync(load => load.Id == addition.LoadId, cancellationToken))
            throw new ImportEndedException();

        long[] listedTagIds = addition.Rows.OfType<ProjectTag>().Select(listing => listing.TagId).Distinct().ToArray();
        if (listedTagIds.Length > 0)
            await db.Tags.Include(tag => tag.Listings).Where(tag => listedTagIds.Contains(tag.Id)).LoadAsync(cancellationToken);

        db.AddRange(addition.Rows);
        db.AddRange(addition.Report);
        db.UpdateRange(addition.Dependencies);
        await db.SaveChangesAsync(cancellationToken);
        foreach (string key in addition.Rows.OfType<Attachment>().Where(attachment => attachment.Scan == ScanState.Scanning && attachment.StorageKey != null).Select(attachment => attachment.StorageKey!))
            await jobs.EnqueueAsync(new ScanAttachment(key), cancellationToken);

        foreach (Attachment picture in addition.Rows.OfType<Attachment>().Where(attachment => attachment.ShouldGetSmallCopy))
            await jobs.EnqueueAsync(new MakeSmallCopy(picture.StorageKey!), cancellationToken);

        db.ChangeTracker.Clear();
    });

    public Task ChangeTasksAsync(ImportedTasks tasks, Func<Task> decide, CancellationToken cancellationToken) => ChangeAsync(tasks.LoadId, async () =>
    {
        await HoldTasksAsync(tasks.TaskIds, cancellationToken);
        await decide();
    }, cancellationToken);

    public Task ChangeProjectsAsync(ImportedProjects projects, Func<Task> decide, CancellationToken cancellationToken) => ChangeAsync(projects.LoadId, async () =>
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = ANY({projects.ProjectIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);
        await decide();
    }, cancellationToken);

    public Task ChangeGoalsAsync(ImportedGoals goals, Func<Task> decide, CancellationToken cancellationToken) => ChangeAsync(goals.LoadId, async () =>
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM goals WHERE id = ANY({goals.GoalIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);
        await decide();
    }, cancellationToken);

    public Task HoldTasksAsync(long[] taskIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = ANY({taskIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    public async Task RemoveAsync(ImportRemoval removal, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        long loadId = removal.LoadId;
        string? gid = removal.AsanaGid;
        IQueryable<Project> projects = db.Projects.IgnoreQueryFilters().Where(project => project.ImportLoadId == loadId && (gid == null || project.AsanaGid == gid));
        IQueryable<long> projectIds = projects.Select(project => project.Id);
        IQueryable<TaskItem> tasks = db.Tasks.IgnoreQueryFilters().Where(task => task.ImportLoadId == loadId && (gid == null || projectIds.Contains(task.ProjectId)));
        IQueryable<Portfolio> portfolios = db.Portfolios.Where(portfolio => portfolio.ImportLoadId == loadId && (gid == null || portfolio.AsanaGid == gid));
        IQueryable<Goal> goals = db.Goals.IgnoreQueryFilters().Where(goal => goal.ImportLoadId == loadId && (gid == null || goal.AsanaGid == gid));
        IQueryable<Attachment> files = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.StorageKey != null
                                                                                                && (tasks.Any(task => task.Id == attachment.TaskId) || projectIds.Contains(attachment.ProjectId!.Value)
                                                                                                    || goals.Any(goal => goal.Id == attachment.GoalId)
                                                                                                    || projectIds.Contains(attachment.Form!.ProjectId)
                                                                                                    || projectIds.Contains(attachment.TaskTemplate!.ProjectId!.Value)));
        await db.ChangeHoldingImportAsync(async () =>
        {
            reach.Record(db, await reach.ReachOfImportedAsync(db, new ImportedReach(projects, portfolios, goals, tasks), cancellationToken));
            await QueueReleasesAsync(files, cancellationToken);
            while (await tasks.Where(task => !db.Tasks.IgnoreQueryFilters().Any(child => child.ParentId == task.Id)).ExecuteDeleteAsync(cancellationToken) > 0)
            {
            }

            await goals.ExecuteDeleteAsync(cancellationToken);
            await portfolios.ExecuteDeleteAsync(cancellationToken);
            await projects.ExecuteDeleteAsync(cancellationToken);
            await db.ImportedDependencies.Where(dependency => dependency.LoadId == loadId && (gid == null || dependency.SourceGid == gid)).ExecuteDeleteAsync(cancellationToken);
            await db.ImportReportEntries.Where(entry => entry.LoadId == loadId && (gid == null || entry.SourceGid == gid)).ExecuteDeleteAsync(cancellationToken);
            if (gid is null)
                await db.Tags.Where(tag => tag.ImportLoadId == loadId).ExecuteDeleteAsync(cancellationToken);
        });
    }

    /// <summary>Runs <paramref name="change" /> and saves, while the load with the id <paramref name="loadId" /> runs.</summary>
    private Task ChangeAsync(long loadId, Func<Task> change, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        triggers.StartNone();
        db.ChangeTracker.Clear();
        if (!await db.ImportLoads.Running().AnyAsync(load => load.Id == loadId, cancellationToken))
            throw new ImportEndedException();

        await change();
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    });

    private async Task QueueReleasesAsync(IQueryable<Attachment> files, CancellationToken cancellationToken)
    {
        long after = 0;
        while (true)
        {
            long previous = after;
            List<ReleasedFile> page = await files.Where(attachment => attachment.Id > previous).OrderBy(attachment => attachment.Id).Select(attachment => new ReleasedFile(attachment.Id, attachment.StorageKey!))
                .Take(FILES_PER_PAGE).ToListAsync(cancellationToken);
            if (page.Count == 0)
                return;

            foreach (ReleasedFile file in page)
                await jobs.EnqueueAsync(new ReleaseAttachmentContent(file.Key), cancellationToken);

            after = page[^1].Id;
            db.ChangeTracker.Clear();
        }
    }

    private sealed record ReleasedFile(long Id, string Key);
}
