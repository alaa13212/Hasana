using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDescriptionHistory(HasanaDbContext db, IProjectActivityLog activity, IChangeActor actor, TimeProvider clock) : IProjectDescriptionHistory
{
    public async Task<ProjectDescriptionRevision?> RecordAsync(ProjectDescriptionEdit edit, CancellationToken cancellationToken)
    {
        ProjectActivity? latest = await db.ProjectActivities.Include(entry => entry.Revision)
            .Where(entry => entry.ProjectId == edit.ProjectId && entry.Kind == ProjectActivityKind.DescriptionChanged)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id)
            .FirstOrDefaultAsync(cancellationToken);
        DescriptionFold fold = DescriptionFolds.Apply(latest, new DescriptionEditBy(actor.RequireMaker(), clock.GetUtcNow(), edit.Before, edit.After, edit.Version));
        if (fold == DescriptionFold.Cancelled)
        {
            db.ProjectActivities.Remove(latest!);
            return null;
        }

        if (fold == DescriptionFold.Extended)
            return latest!.Revision;

        ProjectDescriptionRevision revision = new() { Before = edit.Before, After = edit.After, Version = edit.Version };
        activity.Record(edit.ProjectId, new ProjectActivityChange(ProjectActivityKind.DescriptionChanged)).Revision = revision;
        return revision;
    }
}
