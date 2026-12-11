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

        List<TaskPage> tasks = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => taskIds.Contains(task.Id))
            .Select(task => new TaskPage(task.Id, task.Name, task.ProjectId, task.ParentId ?? task.Id)).ToListAsync(cancellationToken);
        long[] listed = tasks.Select(task => task.ListedId).Distinct().ToArray();
        ILookup<long, long> readable = (await (
                from home in db.TaskHomes.AsNoTracking().Where(item => listed.Contains(item.TaskId))
                join project in db.Projects.AsNoTracking().Where(scope.Projects) on home.ProjectId equals project.Id
                select new { home.TaskId, home.ProjectId })
            .ToListAsync(cancellationToken)).ToLookup(home => home.TaskId, home => home.ProjectId);
        return tasks.Select(task => task with { PageProjectId = PageProjectOf(task, readable[task.ListedId].ToList()) }).ToList();
    }

    private static long? PageProjectOf(TaskPage task, List<long> readableProjectIds)
    {
        if (readableProjectIds.Count == 0)
            return null;

        return readableProjectIds.Contains(task.OwnerProjectId) ? task.OwnerProjectId : readableProjectIds.Min();
    }
}
