using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads who created a task.</summary>
internal static class TaskCreationExtensions
{
    /// <summary>The ids of the people who created the task with <paramref name="taskId" />, the first of them first; none when no person did.</summary>
    public static IQueryable<long?> CreatorIdsOf(this HasanaDbContext db, long taskId) =>
        db.TaskActivities
            .Where(entry => entry.TaskId == taskId && ActivityKindExtensions.CREATION_KINDS.Contains(entry.Kind) && entry.ActorId != null)
            .OrderBy(entry => entry.Id)
            .Select(entry => entry.ActorId);
}
