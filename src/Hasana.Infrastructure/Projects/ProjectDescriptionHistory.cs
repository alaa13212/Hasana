using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDescriptionHistory(HasanaDbContext db, IProjectActivityLog activity, IChangeActor actor, TimeProvider clock) : IProjectDescriptionHistory
{
    private static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(5);

    public async Task RecordAsync(ProjectDescriptionEdit edit, CancellationToken cancellationToken)
    {
        ProjectActivity? latest = await db.ProjectActivities.Include(entry => entry.Revision)
            .Where(entry => entry.ProjectId == edit.ProjectId && entry.Kind == ProjectActivityKind.DescriptionChanged)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (latest?.Revision is { } revision && Continues(latest, edit))
        {
            if (edit.After == revision.Before)
                db.ProjectActivities.Remove(latest);
            else
                revision.After = edit.After;

            return;
        }

        activity.Record(edit.ProjectId, new ProjectActivityChange(ProjectActivityKind.DescriptionChanged)).Revision = new ProjectDescriptionRevision { Before = edit.Before, After = edit.After };
    }

    private bool Continues(ProjectActivity latest, ProjectDescriptionEdit edit) =>
        latest.ActorId == actor.RequirePersonId()
        && latest.IsByAgent == actor.IsAgent
        && clock.GetUtcNow() - latest.At <= WINDOW
        && latest.Revision!.After == edit.Before;
}
