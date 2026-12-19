using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamSeatExtensions
{
    /// <summary>Whether a task of the team may stay with or return to the person, who is held until the change ends.</summary>
    public static async Task<bool> HoldsAssignableSeatAsync(this HasanaDbContext db, AssignmentPlacement seat, CancellationToken cancellationToken)
    {
        long personId = seat.AssigneeId!.Value;
        await db.HoldPersonSharedAsync(personId, cancellationToken);
        TeamRole? role = await db.TeamMemberships
            .Where(membership => membership.PersonId == personId && membership.TeamId == seat.TeamId && membership.Person.DeactivatedAt == null)
            .Select(membership => (TeamRole?)membership.Role)
            .SingleOrDefaultAsync(cancellationToken);
        return AssignmentRule.CheckAssignee(role) is null;
    }
}
