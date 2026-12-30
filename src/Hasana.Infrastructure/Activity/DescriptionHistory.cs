using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class DescriptionHistory(HasanaDbContext db, IActivityLog activity, IChangeActor actor, TimeProvider clock) : IDescriptionHistory
{
    public async Task<DescriptionRevision?> RecordAsync(DescriptionEdit edit, CancellationToken cancellationToken)
    {
        TaskActivity? latest = await db.TaskActivities.Include(entry => entry.Revision)
            .Where(entry => entry.TaskId == edit.Task.Id && entry.Kind == ActivityKind.DescriptionChanged)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id)
            .FirstOrDefaultAsync(cancellationToken);
        DescriptionFold fold = DescriptionFolds.Apply(latest, new DescriptionEditBy(actor.RequireMaker(), clock.GetUtcNow(), edit.Before, edit.After, edit.Task.DescriptionVersion));
        if (fold == DescriptionFold.Cancelled)
        {
            db.TaskActivities.Remove(latest!);
            return null;
        }

        if (fold == DescriptionFold.Extended)
            return latest!.Revision;

        DescriptionRevision revision = new() { Before = edit.Before, After = edit.After, Version = edit.Task.DescriptionVersion };
        activity.Record(edit.Task, new ActivityChange(ActivityKind.DescriptionChanged)).Revision = revision;
        return revision;
    }
}
