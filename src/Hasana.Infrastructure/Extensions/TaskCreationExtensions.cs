using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads who created a task.</summary>
internal static class TaskCreationExtensions
{
    /// <summary>The ids of the people who created the task with <paramref name="taskId" />, the first of them first; none when no person did.</summary>
    public static IQueryable<long?> CreatorIdsOf(this HasanaDbContext db, long taskId) =>
        db.TaskActivities
            .Where(entry => entry.TaskId == taskId && (entry.Kind == ActivityKind.Created || entry.Kind == ActivityKind.CreatedByRepeat) && entry.ActorId != null)
            .OrderBy(entry => entry.Id)
            .Select(entry => entry.ActorId);
}
