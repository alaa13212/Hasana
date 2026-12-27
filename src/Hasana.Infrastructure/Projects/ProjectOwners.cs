using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectOwners(HasanaDbContext db, ITeamRights rights) : IProjectOwners
{
    public async Task RequireAsync(long personId, long teamId, CancellationToken cancellationToken)
    {
        await db.HoldPersonAsync(personId, cancellationToken);
        if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        if (!await MayOwnAsync(personId, teamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectOwnerNotInTeam);
    }

    public async Task<bool> MayOwnAsync(long personId, long teamId, CancellationToken cancellationToken) =>
        Project.CanBeOwner(await rights.GetAsync(personId, teamId, cancellationToken));

    public async Task<IReadOnlyList<PersonSummary>> ReadCandidatesAsync(long teamId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] teamIds = tree.SelfAndAbove(teamId);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Person)
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return PersonSummary.ByName(memberships.GroupBy(membership => membership.PersonId)
            .Where(held => Project.CanBeOwner(tree.RightsIn(teamId, held)))
            .Select(held => held.First().Person));
    }
}
