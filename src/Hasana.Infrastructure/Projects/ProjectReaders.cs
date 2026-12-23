using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectReaders(HasanaDbContext db) : IProjectReaders
{
    public async Task<IReadOnlySet<long>> AmongAsync(Project project, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadChangedTeamTreeAsync(cancellationToken);
        List<Person> people = await db.People.Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        ILookup<long, TeamMembership> held = (await db.ReadMembershipsAsync(personIds, cancellationToken)).ToLookup(membership => membership.PersonId);
        HashSet<long> members = (await db.ProjectMembers.AsNoTracking().Where(member => member.ProjectId == project.Id && personIds.Contains(member.PersonId))
            .Select(member => member.PersonId).ToListAsync(cancellationToken)).ToHashSet();
        return people.Where(person => !person.IsDeactivated && project.IsReadableBy(
                tree.RightsIn(project.TeamId, WorkspaceStanding.Of(person, held[person.Id])),
                new ReaderStanding(person.IsWorkspaceAdmin, members.Contains(person.Id))))
            .Select(person => person.Id)
            .ToHashSet();
    }

    public async Task<IReadOnlyList<Person>> AllAsync(Project project, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        bool isPublic = project.Visibility == ItemVisibility.Public;
        return await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null)
            .Where(new ReaderConditions<Person>(
                person => person.IsWorkspaceAdmin,
                _ => isPublic,
                db.WorksOnProjectsOf(project.TeamId, tree),
                person => db.ProjectMembers.Any(member => member.ProjectId == project.Id && member.PersonId == person.Id)).MayRead)
            .ToListAsync(cancellationToken);
    }
}
