using Hasana.Application.SignIn;
using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class DescriptionHistory(HasanaDbContext db, IActivityLog activity, ICurrentSession session, TimeProvider clock) : IDescriptionHistory
{
    public async Task RecordAsync(DescriptionEdit edit, CancellationToken cancellationToken)
    {
        TaskActivity? latest = await db.TaskActivities.Include(entry => entry.Revision)
            .Where(entry => entry.TaskId == edit.Task.Id && entry.Kind == ActivityKind.DescriptionChanged)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id)
            .FirstOrDefaultAsync(cancellationToken);
        DescriptionFold fold = DescriptionFolds.Apply(latest, new DescriptionEditBy(session.RequirePersonId(), session.IsAgent, clock.GetUtcNow(), edit.Before, edit.After));
        if (fold == DescriptionFold.Cancelled)
            db.TaskActivities.Remove(latest!);

        if (fold != DescriptionFold.Separate)
            return;

        activity.Record(edit.Task, new ActivityChange(ActivityKind.DescriptionChanged)).Revision = new DescriptionRevision { Before = edit.Before, After = edit.After };
    }
}
