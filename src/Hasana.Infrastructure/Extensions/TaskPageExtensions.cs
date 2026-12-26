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
    public static Task<List<TaskPage>> ReadTaskPagesAsync(this HasanaDbContext db, ReadScope scope, IQueryable<TaskItem> source, CancellationToken cancellationToken) =>
        db.PlaceAsync(scope, source.Where(scope.Tasks), cancellationToken);

    /// <summary>The same for a caller who has made sure that the reader may read every task of <paramref name="taskIds" />.</summary>
    public static async Task<List<TaskPage>> ReadPagesOfReadableTasksAsync(this HasanaDbContext db, ReadScope scope, long[] taskIds, CancellationToken cancellationToken) =>
        taskIds.Length == 0 ? [] : await db.PlaceAsync(scope, db.Tasks.Where(task => taskIds.Contains(task.Id)), cancellationToken);

    /// <summary>The pages of <paramref name="readableTasks" />, all of which the reader may read.</summary>
    private static async Task<List<TaskPage>> PlaceAsync(this HasanaDbContext db, ReadScope scope, IQueryable<TaskItem> readableTasks, CancellationToken cancellationToken)
    {
        List<ReadableTask> tasks = await readableTasks.AsNoTracking().Select(task => new ReadableTask(task.Id, task.Name, task.ProjectId)).ToListAsync(cancellationToken);
        if (tasks.Count == 0)
            return [];

        long[] foundIds = tasks.Select(task => task.Id).ToArray();
        IQueryable<TaskListing> listings = db.TaskListings(db.Tasks.Where(task => foundIds.Contains(task.Id)));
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
