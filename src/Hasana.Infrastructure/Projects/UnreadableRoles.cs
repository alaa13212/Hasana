using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class UnreadableRoles(HasanaDbContext db, IProjectReaders readers, IProjectActivityLog activity, IChangeActor actor) : IUnreadableRoles
{
    public async Task DropAsync(Expression<Func<ProjectRole, bool>> among, CancellationToken cancellationToken)
    {
        List<ProjectRole> roles = await db.ProjectRoles.IgnoreQueryFilters().Include(role => role.Project).Where(among).ToListAsync(cancellationToken);
        foreach (IGrouping<long, ProjectRole> ofProject in roles.GroupBy(role => role.ProjectId))
        {
            IReadOnlySet<long> reading = await readers.AmongAsync(ofProject.First().Project, ofProject.Select(role => role.PersonId).ToArray(), cancellationToken);
            foreach (ProjectRole role in ofProject.Where(role => !reading.Contains(role.PersonId)))
            {
                db.ProjectRoles.Remove(role);
                activity.Record(role.ProjectId, new ProjectActivityChange(ProjectActivityKind.RoleChanged)
                {
                    RolePersonId = role.PersonId,
                    FromLabelOrName = role.Label,
                    FallbackActorId = actor.PersonId ?? role.PersonId,
                });
            }
        }
    }
}
