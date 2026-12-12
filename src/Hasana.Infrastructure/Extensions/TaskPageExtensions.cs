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
    public static async Task<List<TaskPage>> ReadTaskPagesAsync(this HasanaDbContext db, ReadScope scope, long[] taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Length == 0)
            return [];

        List<ReadableTask> tasks = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => taskIds.Contains(task.Id))
            .Select(task => new ReadableTask(task.Id, task.Name, task.ProjectId)).ToListAsync(cancellationToken);
        ILookup<long, long> ancestors = (await db.TaskAncestors.AsNoTracking().Where(above => taskIds.Contains(above.TaskId)).ToListAsync(cancellationToken))
            .ToLookup(above => above.TaskId, above => above.AncestorId);
        long[] listed = tasks.SelectMany(task => ancestors[task.Id].Append(task.Id)).Distinct().ToArray();
        ILookup<long, long> readable = (await (
                from home in db.TaskHomes.AsNoTracking().Where(item => listed.Contains(item.TaskId))
                join project in db.Projects.AsNoTracking().Where(scope.Projects) on home.ProjectId equals project.Id
                select new { home.TaskId, home.ProjectId })
            .ToListAsync(cancellationToken)).ToLookup(home => home.TaskId, home => home.ProjectId);
        return tasks.Select(task => new TaskPage(task.Id, task.Name, PageProjectOf(task, ancestors[task.Id].Append(task.Id).SelectMany(id => readable[id]).ToList()))).ToList();
    }

    private static long? PageProjectOf(ReadableTask task, List<long> readableProjectIds)
    {
        if (readableProjectIds.Count == 0)
            return null;

        return readableProjectIds.Contains(task.OwnerProjectId) ? task.OwnerProjectId : readableProjectIds.Min();
    }

    private sealed record ReadableTask(long Id, string Name, long OwnerProjectId);
}
