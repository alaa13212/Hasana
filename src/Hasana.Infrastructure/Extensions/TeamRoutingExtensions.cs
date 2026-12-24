using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Who is asked to act for a team: its own lead and Dispatchers and, while it has no lead, the leads of the nearest team above with one.</summary>
internal static class TeamRoutingExtensions
{
    public static readonly TeamRole[] ADDRESSED_ROLES = [TeamRole.Lead, TeamRole.Dispatcher];

    /// <summary>The ids of the active people asked to act for each of <paramref name="teamIds" />, leaving out <paramref name="exceptPersonId" />.</summary>
    public static async Task<Dictionary<long, long[]>> ReadRoutersAsync(this HasanaDbContext db, IReadOnlyCollection<long> teamIds, long? exceptPersonId, CancellationToken cancellationToken)
    {
        if (teamIds.Count == 0)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        Dictionary<long, long[]> chains = teamIds.Distinct().ToDictionary(teamId => teamId, teamId => tree.AncestorsOf(teamId).Prepend(teamId).ToArray());
        long[] asked = chains.Values.SelectMany(chain => chain).Distinct().ToArray();
        List<TeamMembership> seats = await db.TeamMemberships.AsNoTracking()
            .Where(membership => asked.Contains(membership.TeamId) && ADDRESSED_ROLES.Contains(membership.Role)
                                                                   && (exceptPersonId == null || membership.PersonId != exceptPersonId.Value)
                                                                   && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return chains.ToDictionary(chain => chain.Key, chain => RoutersOf(chain.Value, seats));
    }

    /// <summary>The ids of the active people who answer Access requests for items of the team with <paramref name="teamId" />, or, when it is null, for Organisation goals, leaving out <paramref name="exceptPersonId" />.</summary>
    public static async Task<long[]> ReadAccessAnswerersAsync(this HasanaDbContext db, long? teamId, long? exceptPersonId, CancellationToken cancellationToken) => teamId is { } owningId
        ? (await db.ReadRoutersAsync([owningId], exceptPersonId, cancellationToken))[owningId]
        : await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).Where(person => exceptPersonId == null || person.Id != exceptPersonId.Value)
            .Select(person => person.Id).ToArrayAsync(cancellationToken);

    /// <summary>The ids of the active leads of each of <paramref name="teamIds" />, or while one has none of the nearest team above with one; empty when none has.</summary>
    public static async Task<Dictionary<long, long[]>> ReadNearestLeadsAsync(this HasanaDbContext db, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken)
    {
        if (teamIds.Count == 0)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        Dictionary<long, long[]> chains = teamIds.Distinct().ToDictionary(teamId => teamId, teamId => tree.AncestorsOf(teamId).Prepend(teamId).ToArray());
        long[] asked = chains.Values.SelectMany(chain => chain).Distinct().ToArray();
        List<TeamMembership> seats = await db.TeamMemberships.AsNoTracking()
            .Where(membership => asked.Contains(membership.TeamId) && membership.Role == TeamRole.Lead && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return chains.ToDictionary(chain => chain.Key, chain => NearestLeadsOf(chain.Value, seats));
    }

    /// <summary>The ids of the teams the person with <paramref name="personId" /> is asked to act for.</summary>
    public static async Task<long[]> ReadRoutedTeamsAsync(this HasanaDbContext db, long personId, CancellationToken cancellationToken)
    {
        List<long> seated = await db.TeamMemberships.AsNoTracking().Where(membership => membership.PersonId == personId && ADDRESSED_ROLES.Contains(membership.Role))
            .Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        if (seated.Count == 0)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] reachable = tree.TeamIds.Where(id => seated.Any(team => tree.IsSameOrBelow(id, team))).ToArray();
        Dictionary<long, long[]> routers = await db.ReadRoutersAsync(reachable, exceptPersonId: null, cancellationToken);
        return routers.Where(team => team.Value.Contains(personId)).Select(team => team.Key).ToArray();
    }

    /// <summary>The leads of the first team in <paramref name="chain" /> that has one among <paramref name="seats" />.</summary>
    public static long[] NearestLeadsOf(long[] chain, List<TeamMembership> seats) =>
        chain.Select(candidate => seats.Where(seat => seat.TeamId == candidate && seat.Role == TeamRole.Lead).Select(seat => seat.PersonId).ToArray())
            .FirstOrDefault(leads => leads.Length > 0) ?? [];

    private static long[] RoutersOf(long[] chain, List<TeamMembership> seats)
    {
        long teamId = chain[0];
        IEnumerable<long> own = seats.Where(seat => seat.TeamId == teamId).Select(seat => seat.PersonId);
        if (seats.Any(seat => seat.TeamId == teamId && seat.Role == TeamRole.Lead))
            return own.Distinct().ToArray();

        return own.Concat(NearestLeadsOf(chain, seats)).Distinct().ToArray();
    }
}
