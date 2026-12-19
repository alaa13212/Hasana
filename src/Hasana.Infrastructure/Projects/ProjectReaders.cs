using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectReaders(HasanaDbContext db) : IProjectReaders
{
    public async Task<IReadOnlySet<long>> AmongAsync(Project project, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        TeamTree tree = new((await db.Teams.ToListAsync(cancellationToken)).Select(team => new TeamNode(team.Id, team.ParentId)));
        List<Person> people = await db.People.Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.Where(membership => personIds.Contains(membership.PersonId)).ToListAsync(cancellationToken);
        memberships.RemoveAll(membership => db.Entry(membership).State == EntityState.Deleted);
        memberships.AddRange(db.ChangeTracker.Entries<TeamMembership>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity));
        ILookup<long, TeamMembership> held = memberships.ToLookup(membership => membership.PersonId);
        HashSet<long> members = (await db.ProjectMembers.AsNoTracking().Where(member => member.ProjectId == project.Id && personIds.Contains(member.PersonId))
            .Select(member => member.PersonId).ToListAsync(cancellationToken)).ToHashSet();
        return people.Where(person => !person.IsDeactivated && project.IsReadableBy(
                tree.RightsIn(project.TeamId, new WorkspaceStanding(person.IsWorkspaceAdmin, held[person.Id].ToDictionary(membership => membership.TeamId, membership => membership.Role))),
                new ReaderStanding(person.IsWorkspaceAdmin, members.Contains(person.Id))))
            .Select(person => person.Id)
            .ToHashSet();
    }
}
