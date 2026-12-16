using Hasana.Application.SignIn;
using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class DescriptionHistory(HasanaDbContext db, IActivityLog activity, ICurrentSession session, TimeProvider clock) : IDescriptionHistory
{
    private static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(5);

    public async Task RecordAsync(DescriptionEdit edit, CancellationToken cancellationToken)
    {
        TaskActivity? latest = await db.TaskActivities.Include(entry => entry.Revision)
            .Where(entry => entry.TaskId == edit.Task.Id && entry.Kind == ActivityKind.DescriptionChanged)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (latest?.Revision is { } revision && Continues(latest, edit))
        {
            if (edit.After == revision.Before)
                db.TaskActivities.Remove(latest);
            else
                revision.After = edit.After;

            return;
        }

        activity.Record(edit.Task, new ActivityChange(ActivityKind.DescriptionChanged)).Revision = new DescriptionRevision { Before = edit.Before, After = edit.After };
    }

    private bool Continues(TaskActivity latest, DescriptionEdit edit) =>
        latest.ActorId == session.RequirePersonId()
        && latest.IsByAgent == session.IsAgent
        && clock.GetUtcNow() - latest.At <= WINDOW
        && latest.Revision!.After == edit.Before;
}
