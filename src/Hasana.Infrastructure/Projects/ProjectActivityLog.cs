using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectActivityLog(HasanaDbContext db, IChangeActor actor, TimeProvider clock) : IProjectActivityLog
{
    public ProjectActivity Record(long projectId, ProjectActivityChange change)
    {
        ProjectActivity entry = new()
        {
            ProjectId = projectId,
            ActorId = actor.RequirePersonId(),
            IsByAgent = actor.IsAgent,
            At = clock.GetUtcNow(),
            Kind = change.Kind,
            FromVisibility = change.FromVisibility,
            ToVisibility = change.ToVisibility,
        };
        db.ProjectActivities.Add(entry);
        return entry;
    }
}
