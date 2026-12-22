using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the page that shows a task to a reader.</summary>
internal static class TaskPageExtensions
{
    /// <summary>
    ///     The tasks among <paramref name="taskIds" /> that <paramref name="scope" /> may read, each with the project whose page shows it:
    ///     its owning project when the reader may read it, else the readable project that lists it with the lowest id, else none.
    /// </summary>
    public static async Task<List<TaskPage>> ReadTaskPagesAsync(this HasanaDbContext db, ReadScope scope, long[] taskIds, CancellationToken cancellationToken) =>
        taskIds.Length == 0 ? [] : await db.ReadTaskPagesAsync(scope, db.Tasks.Where(task => taskIds.Contains(task.Id)), cancellationToken);

    /// <summary>The same for the tasks of <paramref name="source" />, without reading their ids first.</summary>
    public static async Task<List<TaskPage>> ReadTaskPagesAsync(this HasanaDbContext db, ReadScope scope, IQueryable<TaskItem> source, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> readableTasks = source.AsNoTracking().Where(scope.Tasks);
        List<ReadableTask> tasks = await readableTasks.Select(task => new ReadableTask(task.Id, task.Name, task.ProjectId)).ToListAsync(cancellationToken);
        IQueryable<TaskListing> listings = db.TaskListings(readableTasks);
        ILookup<long, ReadableProject> readable = (await (
                from listing in listings
                join project in db.Projects.AsNoTracking().Where(scope.Projects) on listing.ProjectId equals project.Id
                select new { listing.TaskId, listing.ProjectId, project.Name })
            .ToListAsync(cancellationToken)).ToLookup(listing => listing.TaskId, listing => new ReadableProject(listing.ProjectId, listing.Name));
        return tasks.Select(task => PageOf(task, readable[task.Id].ToList())).ToList();
    }

    private static TaskPage PageOf(ReadableTask task, List<ReadableProject> projects)
    {
        ReadableProject? shownOn = projects.Find(project => project.Id == task.OwnerProjectId) ?? projects.MinBy(project => project.Id);
        return new TaskPage(task.Id, task.Name, shownOn?.Id, shownOn?.Name);
    }

    private sealed record ReadableProject(long Id, string Name);

    private sealed record ReadableTask(long Id, string Name, long OwnerProjectId);
}
