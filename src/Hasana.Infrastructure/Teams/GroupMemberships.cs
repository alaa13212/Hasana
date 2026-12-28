using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Teams;

internal sealed class GroupMemberships(HasanaDbContext db, TimeProvider clock) : IGroupMemberships
{
    public async Task FollowAsync(Person person, IReadOnlyList<string> groups, CancellationToken cancellationToken)
    {
        long personId = person.Id;
        await db.ChangeTogetherAsync(async () =>
        {
            await db.HoldProjectsOwnedByAsync([personId], cancellationToken);
            await db.HoldPersonAsync(personId, cancellationToken);
            if (!await db.People.AnyAsync(candidate => candidate.Id == personId && candidate.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.PersonDeactivated);

            await RecordSeenAsync(groups, cancellationToken);
            WorkspaceStanding standing = GroupMapping.StandingFor(await db.GroupMappings.AsNoTracking().ToListAsync(cancellationToken), groups);
            await SetAsync(personId, standing.Roles, cancellationToken);
            Person followed = await db.People.SingleAsync(candidate => candidate.Id == personId, cancellationToken);
            followed.IsWorkspaceAdmin = standing.IsWorkspaceAdmin;
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task RecordSeenAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken)
    {
        string[] names = groups.Distinct(StringComparer.Ordinal).Where(name => name.Length <= GroupMapping.MAX_GROUP_LENGTH).Order(StringComparer.Ordinal).ToArray();
        DateTimeOffset now = clock.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO seen_groups (name, last_seen_at) SELECT unnest({names}::text[]), {now}
             ON CONFLICT (name) DO UPDATE SET last_seen_at = excluded.last_seen_at
             """,
            cancellationToken);
    }

    /// <summary>Makes the person's memberships those of <paramref name="roles" />, removing only the teams they are no longer in.</summary>
    private async Task SetAsync(long personId, IReadOnlyDictionary<long, TeamRole> roles, CancellationToken cancellationToken)
    {
        List<TeamMembership> held = await db.TeamMemberships.Where(membership => membership.PersonId == personId).ToListAsync(cancellationToken);
        foreach (TeamMembership membership in held)
        {
            if (roles.TryGetValue(membership.TeamId, out TeamRole role))
                membership.Role = role;
            else
                db.TeamMemberships.Remove(membership);
        }

        db.TeamMemberships.AddRange(roles.Where(role => held.All(membership => membership.TeamId != role.Key))
            .Select(role => new TeamMembership { TeamId = role.Key, PersonId = personId, Role = role.Value }));
    }
}
