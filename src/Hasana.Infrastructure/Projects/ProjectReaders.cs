using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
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
                tree.RightsIn(project.TeamId, new WorkspaceStanding(person.IsWorkspaceAdmin, held[person.Id].ToDictionary(membership => membership.TeamId, membership => membership.Role))),
                new ReaderStanding(person.IsWorkspaceAdmin, members.Contains(person.Id))))
            .Select(person => person.Id)
            .ToHashSet();
    }

    public async Task<IReadOnlyList<Person>> AllAsync(Project project, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long teamId = project.TeamId;
        long[] teamIdsAbove = tree.AncestorsOf(teamId).ToArray();
        TeamRole[] ownRoles = RolesWorkingFrom(teamId);
        TeamRole[] rolesAbove = teamIdsAbove.Length > 0 ? RolesWorkingFrom(teamIdsAbove[0]) : [];
        bool isPublic = project.Visibility == ItemVisibility.Public;
        return await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null)
            .Where(new ReaderConditions<Person>(
                person => person.IsWorkspaceAdmin,
                _ => isPublic,
                person => db.TeamMemberships.Any(membership => membership.PersonId == person.Id
                                                               && ((membership.TeamId == teamId && ownRoles.Contains(membership.Role))
                                                                   || (teamIdsAbove.Contains(membership.TeamId) && rolesAbove.Contains(membership.Role)))),
                person => db.ProjectMembers.Any(member => member.ProjectId == project.Id && member.PersonId == person.Id)).MayRead)
            .ToListAsync(cancellationToken);

        // The roles that, held in one team, let a person work on the projects of the owning team.
        TeamRole[] RolesWorkingFrom(long heldInId) => Enum.GetValues<TeamRole>()
            .Where(role => tree.RightsIn(teamId, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [heldInId] = role })).Has(TeamRight.WorkOnProjects))
            .ToArray();
    }
}
