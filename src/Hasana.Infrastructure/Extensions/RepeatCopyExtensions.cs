using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class RepeatCopyExtensions
{
    /// <summary>Whether a Repeat made the task.</summary>
    public static Task<bool> IsRepeatCopyAsync(this HasanaDbContext db, long taskId, CancellationToken cancellationToken) =>
        db.TaskActivities.AnyAsync(entry => entry.TaskId == taskId && entry.Kind == ActivityKind.CreatedByRepeat, cancellationToken);

    /// <summary>The ids of those of the tasks with <paramref name="taskIds" /> that a Repeat made.</summary>
    public static async Task<IReadOnlySet<long>> FindRepeatCopiesAsync(this HasanaDbContext db, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken) =>
        (await db.TaskActivities.Where(entry => taskIds.Contains(entry.TaskId) && entry.Kind == ActivityKind.CreatedByRepeat).Select(entry => entry.TaskId).ToListAsync(cancellationToken)).ToHashSet();
}
