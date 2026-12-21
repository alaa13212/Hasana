using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Workload;

/// <summary>
///     A team's Workload: a group for the team and for every team below it in tree order, each with its members who are not guests and its own Intake,
///     read by a caller of <paramref name="standing" />.
/// </summary>
internal sealed class TeamWorkloadOpening(HasanaDbContext db, WorkloadScope scope, IQueryable<long> viewedProjectIds, TeamSubtree shown, WorkspaceStanding standing)
    : WorkloadOpeningBase(db, scope, shown.Top.Name, viewedProjectIds)
{
    public override IReadOnlyCollection<long> IntakeTeamIds => shown.Ids;

    public override IReadOnlyDictionary<long, TriageRights> Triage => shown.Teams.ToDictionary(team => team.Id, team =>
    {
        TeamRights rights = shown.Tree.RightsIn(team.Id, standing);
        return new TriageRights(TriageRule.MayTriage(rights), TriageRule.MayClaim(rights, team.IsClaimingAllowed));
    });

    public override async Task<IReadOnlyList<SeatedPeople>> ReadSeatedAsync(CancellationToken cancellationToken)
    {
        long[] teamIds = shown.Ids;
        List<TeamMembership> memberships = await Db.TeamMemberships.AsNoTracking()
            .Include(membership => membership.Person)
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        ILookup<long, Person> byTeam = memberships.ToLookup(membership => membership.TeamId, membership => membership.Person);
        return shown.Teams.Select(team => new SeatedPeople(team.Id, team.Name, byTeam[team.Id].ToList())).ToList();
    }

    public override Task<long[]> ReadGroupTeamIdsAsync(CancellationToken cancellationToken) => Task.FromResult(shown.Ids);
}
