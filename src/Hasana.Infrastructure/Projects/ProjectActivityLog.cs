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
            ActorId = actor.PersonId ?? change.FallbackActorId ?? actor.RequirePersonId(),
            IsByAgent = actor.IsAgent,
            At = clock.GetUtcNow(),
            Kind = change.Kind,
            FromVisibility = change.FromVisibility,
            ToVisibility = change.ToVisibility,
            FromCadence = change.FromCadence,
            ToCadence = change.ToCadence,
            FromShiftMode = change.FromShiftMode,
            ToShiftMode = change.ToShiftMode,
            FromDate = change.FromDate,
            ToDate = change.ToDate,
            MilestoneId = change.MilestoneId,
            FromOwnerId = change.FromOwnerId,
            ToOwnerId = change.ToOwnerId,
            RolePersonId = change.RolePersonId,
            FromLabelOrName = change.FromLabelOrName,
            ToLabelOrName = change.ToLabelOrName,
        };
        db.ProjectActivities.Add(entry);
        return entry;
    }
}
