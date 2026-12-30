using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Who is asked to act for a team: its own lead and Dispatchers and, while it has no lead, the leads of the nearest team above with one. Of arrivals in its Intake those leads are told only while it has no Dispatcher either.</summary>
internal static class TeamRoutingExtensions
{
    public static readonly TeamRole[] ADDRESSED_ROLES = [TeamRole.Lead, TeamRole.Dispatcher];

    /// <summary>The ids of the active people asked to act for each of <paramref name="teamIds" />, leaving out <paramref name="exceptPersonId" />.</summary>
    public static Task<Dictionary<long, long[]>> ReadRoutersAsync(this HasanaDbContext db, IReadOnlyCollection<long> teamIds, long? exceptPersonId, CancellationToken cancellationToken) =>
        db.ReadAlongChainsAsync(teamIds, (chain, seats) => RoutersOf(chain, seats.Where(seat => seat.PersonId != exceptPersonId).ToList()), cancellationToken);

    /// <summary>The ids of the active people told of what lands in the Intake of each of <paramref name="teamIds" />: its own leads and Dispatchers or, while it has neither, the leads of the nearest team above with one; empty when none has.</summary>
    public static Task<Dictionary<long, long[]>> ReadArrivalRecipientsAsync(this HasanaDbContext db, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken) =>
        db.ReadAlongChainsAsync(teamIds, ArrivalRecipientsOf, cancellationToken);

    /// <summary>The ids of the active people asked to act for the team with <paramref name="teamId" />, or, when it is null, of the active Workspace admins, leaving out <paramref name="exceptPersonId" />.</summary>
    public static async Task<long[]> ReadRoutersOrAdminsAsync(this HasanaDbContext db, long? teamId, long? exceptPersonId, CancellationToken cancellationToken) => teamId is { } owningId
        ? (await db.ReadRoutersAsync([owningId], exceptPersonId, cancellationToken))[owningId]
        : await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).Where(person => exceptPersonId == null || person.Id != exceptPersonId.Value)
            .Select(person => person.Id).ToArrayAsync(cancellationToken);

    /// <summary>Those of <paramref name="teamIds" />, where null stands for the Organisation, that <see cref="ReadRoutersOrAdminsAsync" /> names the person with <paramref name="personId" /> for.</summary>
    public static async Task<IReadOnlySet<long?>> FindRoutedToAsync(this HasanaDbContext db, IReadOnlyCollection<long?> teamIds, long personId, CancellationToken cancellationToken)
    {
        Dictionary<long, long[]> routers = await db.ReadRoutersAsync(teamIds.OfType<long>().ToArray(), exceptPersonId: null, cancellationToken);
        HashSet<long?> found = routers.Where(team => team.Value.Contains(personId)).Select(team => (long?)team.Key).ToHashSet();
        if (teamIds.Contains(null) && await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(person => person.Id == personId, cancellationToken))
            found.Add(null);

        return found;
    }

    /// <summary>The ids of the active leads of each of <paramref name="teamIds" />, or while one has none of the nearest team above with one; empty when none has.</summary>
    public static Task<Dictionary<long, long[]>> ReadNearestLeadsAsync(this HasanaDbContext db, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken) =>
        db.ReadAlongChainsAsync(teamIds, NearestLeadsOf, cancellationToken);

    /// <summary>The ids of the teams the person with <paramref name="personId" /> is asked to act for.</summary>
    public static Task<long[]> ReadRoutedTeamsAsync(this HasanaDbContext db, long personId, CancellationToken cancellationToken) =>
        db.ReadTeamsOfAsync(new SeatedPerson(personId, ADDRESSED_ROLES), RoutersOf, cancellationToken);

    /// <summary>The ids of the teams <see cref="ReadNearestLeadsAsync" /> names the person with <paramref name="personId" /> for.</summary>
    public static Task<long[]> ReadLedTeamsAsync(this HasanaDbContext db, long personId, CancellationToken cancellationToken) =>
        db.ReadTeamsOfAsync(new SeatedPerson(personId, [TeamRole.Lead]), NearestLeadsOf, cancellationToken);

    /// <summary>The leads of the first team in <paramref name="chain" /> that has one among <paramref name="seats" />.</summary>
    public static long[] NearestLeadsOf(long[] chain, List<TeamMembership> seats) =>
        chain.Select(candidate => seats.Where(seat => seat.TeamId == candidate && seat.Role == TeamRole.Lead).Select(seat => seat.PersonId).ToArray())
            .FirstOrDefault(leads => leads.Length > 0) ?? [];

    /// <summary>The ids of the teams for which <paramref name="choose" />, as <see cref="ReadAlongChainsAsync" /> calls it, picks <paramref name="person" />, who is picked only through a seat in one of their roles.</summary>
    private static async Task<long[]> ReadTeamsOfAsync(this HasanaDbContext db, SeatedPerson person, Func<long[], List<TeamMembership>, long[]> choose, CancellationToken cancellationToken)
    {
        List<long> seated = await db.TeamMemberships.AsNoTracking().Where(membership => membership.PersonId == person.Id && person.Roles.Contains(membership.Role))
            .Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        if (seated.Count == 0)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] reachable = tree.TeamIds.Where(id => seated.Any(team => tree.IsSameOrBelow(id, team))).ToArray();
        Dictionary<long, long[]> chosen = await db.ReadAlongChainsAsync(reachable, choose, cancellationToken);
        return chosen.Where(team => team.Value.Contains(person.Id)).Select(team => team.Key).ToArray();
    }

    /// <summary>
    ///     For each of <paramref name="teamIds" />, the ids <paramref name="choose" /> picks from its chain, which is the team and those above it, nearest first,
    ///     and the seats that active leads and Dispatchers hold there.
    /// </summary>
    private static async Task<Dictionary<long, long[]>> ReadAlongChainsAsync(this HasanaDbContext db, IReadOnlyCollection<long> teamIds, Func<long[], List<TeamMembership>, long[]> choose, CancellationToken cancellationToken)
    {
        if (teamIds.Count == 0)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        Dictionary<long, long[]> chains = teamIds.Distinct().ToDictionary(teamId => teamId, tree.SelfAndAbove);
        long[] asked = chains.Values.SelectMany(chain => chain).Distinct().ToArray();
        List<TeamMembership> seats = await db.TeamMemberships.AsNoTracking()
            .Where(membership => asked.Contains(membership.TeamId) && ADDRESSED_ROLES.Contains(membership.Role) && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return chains.ToDictionary(chain => chain.Key, chain => choose(chain.Value, seats));
    }

    private static long[] ArrivalRecipientsOf(long[] chain, List<TeamMembership> seats)
    {
        long[] own = seats.Where(seat => seat.TeamId == chain[0]).Select(seat => seat.PersonId).ToArray();
        return own.Length > 0 ? own : NearestLeadsOf(chain, seats);
    }

    private static long[] RoutersOf(long[] chain, List<TeamMembership> seats)
    {
        long teamId = chain[0];
        IEnumerable<long> own = seats.Where(seat => seat.TeamId == teamId).Select(seat => seat.PersonId);
        if (seats.Any(seat => seat.TeamId == teamId && seat.Role == TeamRole.Lead))
            return own.Distinct().ToArray();

        return own.Concat(NearestLeadsOf(chain, seats)).Distinct().ToArray();
    }

    /// <summary>A person and the roles whose seats count.</summary>
    private readonly record struct SeatedPerson(long Id, TeamRole[] Roles);
}
