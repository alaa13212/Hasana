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
            From = change.From,
            To = change.To,
        };
        db.ProjectActivities.Add(entry);
        return entry;
    }
}
