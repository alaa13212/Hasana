using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectRoleService(HasanaDbContext db, IWorkChanges changes, IProjectAccess access, IProjectReaders readers, IProjectActivityLog activity) : IProjectRoleService
{
    public async Task SetRoleAsync(ProjectRoleForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        string label = form.Label.Trim();
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            await db.HoldPersonAsync(personId, cancellationToken);
            if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            Project project = await db.Projects.AsNoTracking().SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            if (!(await readers.AmongAsync(project, [personId], cancellationToken)).Contains(personId))
                throw new RefusedException(Refusal.ProjectRolePersonCannotRead);

            ProjectRole? held = await db.ProjectRoles.SingleOrDefaultAsync(role => role.ProjectId == form.ProjectId && role.PersonId == personId, cancellationToken);
            if (held?.Label == label)
                return;

            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.RoleChanged) { RolePersonId = personId, FromText = held?.Label, ToText = label });
            if (held is null)
                db.ProjectRoles.Add(new ProjectRole { ProjectId = form.ProjectId, PersonId = personId, Label = label });
            else
                held.Label = label;
        }, cancellationToken);
    }

    public async Task RemoveRoleAsync(long projectId, long personId, CancellationToken cancellationToken) =>
        await changes.ChangeProjectAsync(projectId, async () =>
        {
            ProjectRole? held = await db.ProjectRoles.SingleOrDefaultAsync(role => role.ProjectId == projectId && role.PersonId == personId, cancellationToken);
            if (held is null)
                return;

            activity.Record(projectId, new ProjectActivityChange(ProjectActivityKind.RoleChanged) { RolePersonId = personId, FromText = held.Label });
            db.ProjectRoles.Remove(held);
        }, cancellationToken);

    public async Task<IReadOnlyList<PersonSummary>> GetRoleCandidatesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        await access.RequireWorkAsync(project.TeamId, cancellationToken);
        IQueryable<Person> active = db.People.AsNoTracking().Where(person => person.DeactivatedAt == null);
        if (project.Visibility == ProjectVisibility.Private)
        {
            long[] teamIds = (await db.ReadTeamTreeAsync(cancellationToken)).SelfAndAbove(project.TeamId);
            active = active.Where(person => person.IsWorkspaceAdmin
                                            || db.ProjectMembers.Any(member => member.ProjectId == projectId && member.PersonId == person.Id)
                                            || db.TeamMemberships.Any(membership => membership.PersonId == person.Id && teamIds.Contains(membership.TeamId)));
        }

        List<Person> people = await active.ToListAsync(cancellationToken);
        IReadOnlySet<long> reading = await readers.AmongAsync(project, people.Select(person => person.Id).ToArray(), cancellationToken);
        return people.Where(person => reading.Contains(person.Id))
            .OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(person => person.Id)
            .Select(PersonSummary.From)
            .ToList();
    }
}
