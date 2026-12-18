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

    /// <summary>The ids of the teams the person with <paramref name="personId" /> is asked to act for.</summary>
    public static async Task<long[]> ReadRoutedTeamsAsync(this HasanaDbContext db, long personId, CancellationToken cancellationToken)
    {
        bool isAddressed = await db.TeamMemberships.AnyAsync(membership => membership.PersonId == personId && ADDRESSED_ROLES.Contains(membership.Role), cancellationToken);
        if (!isAddressed)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        Dictionary<long, long[]> routers = await db.ReadRoutersAsync(tree.TeamIds.ToArray(), exceptPersonId: null, cancellationToken);
        return routers.Where(team => team.Value.Contains(personId)).Select(team => team.Key).ToArray();
    }

    private static long[] RoutersOf(long[] chain, List<TeamMembership> seats)
    {
        long teamId = chain[0];
        IEnumerable<long> own = seats.Where(seat => seat.TeamId == teamId).Select(seat => seat.PersonId);
        if (seats.Any(seat => seat.TeamId == teamId && seat.Role == TeamRole.Lead))
            return own.Distinct().ToArray();

        long[] above = chain.Select(candidate => seats.Where(seat => seat.TeamId == candidate && seat.Role == TeamRole.Lead).Select(seat => seat.PersonId).ToArray())
            .FirstOrDefault(leads => leads.Length > 0) ?? [];
        return own.Concat(above).Distinct().ToArray();
    }
}
