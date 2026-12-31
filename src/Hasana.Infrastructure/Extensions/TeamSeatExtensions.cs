using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamSeatExtensions
{
    /// <summary>Whether a task of the team may stay with or return to the person, who is held until the change ends.</summary>
    public static async Task<bool> HoldsAssignableSeatAsync(this HasanaDbContext db, long teamId, long personId, CancellationToken cancellationToken)
    {
        await db.HoldPersonSharedAsync(personId, cancellationToken);
        TeamRole? role = await db.TeamMemberships.OfTeamsInUse()
            .Where(membership => membership.PersonId == personId && membership.TeamId == teamId && membership.Person.DeactivatedAt == null)
            .Select(membership => (TeamRole?)membership.Role)
            .SingleOrDefaultAsync(cancellationToken);
        return AssignmentRule.CheckAssignee(role) is null;
    }

    /// <summary>The ids of those told that a task is back when it returns along <paramref name="back" />, null for none: the person it returns to or, when it may not, those who hear of arrivals in the Intake.</summary>
    public static async Task<IReadOnlyCollection<long>> ReadReceiverIdsAsync(this HasanaDbContext db, ChainReturn? back, CancellationToken cancellationToken)
    {
        if (back is null)
            return [];

        return await db.HoldsAssignableSeatAsync(back.TeamId, back.PersonId, cancellationToken)
            ? [back.PersonId]
            : (await db.ReadArrivalRecipientsAsync([back.TeamId], cancellationToken))[back.TeamId];
    }
}
