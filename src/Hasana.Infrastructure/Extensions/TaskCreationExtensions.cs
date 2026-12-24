using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads who created a task.</summary>
internal static class TaskCreationExtensions
{
    /// <summary>The ids of the people who created the task with <paramref name="taskId" />, the first of them first; none when no person did.</summary>
    public static IQueryable<long?> CreatorIdsOf(this HasanaDbContext db, long taskId) =>
        db.CreationsOf([taskId]).OrderBy(entry => entry.Id).Select(entry => entry.ActorId);

    /// <summary>The entries of a person creating any of the tasks with <paramref name="taskIds" />.</summary>
    public static IQueryable<TaskActivity> CreationsOf(this HasanaDbContext db, IReadOnlyCollection<long> taskIds) =>
        db.TaskActivities.Where(entry => taskIds.Contains(entry.TaskId) && ActivityKindExtensions.CREATION_KINDS.Contains(entry.Kind) && entry.ActorId != null);
}
