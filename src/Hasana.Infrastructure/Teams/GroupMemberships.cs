using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.Teams;

internal sealed class GroupMemberships(HasanaDbContext db, TimeProvider clock) : IGroupMemberships
{
    public async Task FollowAsync(Person person, IReadOnlyList<string> groups, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await RecordSeenAsync(groups, cancellationToken);
        WorkspaceStanding standing = GroupMapping.StandingFor(await db.GroupMappings.AsNoTracking().ToListAsync(cancellationToken), groups);
        await db.TeamMemberships.Where(membership => membership.PersonId == person.Id).ExecuteDeleteAsync(cancellationToken);
        db.TeamMemberships.AddRange(standing.Roles.Select(role => new TeamMembership { TeamId = role.Key, PersonId = person.Id, Role = role.Value }));
        person.IsWorkspaceAdmin = standing.IsWorkspaceAdmin;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RecordSeenAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken)
    {
        string[] names = groups.Distinct(StringComparer.Ordinal).Where(name => name.Length <= GroupMapping.MAX_GROUP_LENGTH).ToArray();
        DateTimeOffset now = clock.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO seen_groups (name, last_seen_at) SELECT unnest({names}::text[]), {now}
             ON CONFLICT (name) DO UPDATE SET last_seen_at = excluded.last_seen_at
             """,
            cancellationToken);
    }
}
