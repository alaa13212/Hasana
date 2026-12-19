using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class RepeatCopyExtensions
{
    /// <summary>Whether a Repeat made the task.</summary>
    public static Task<bool> IsRepeatCopyAsync(this HasanaDbContext db, long taskId, CancellationToken cancellationToken) =>
        db.TaskActivities.AnyAsync(entry => entry.TaskId == taskId && entry.Kind == ActivityKind.CreatedByRepeat, cancellationToken);
}
