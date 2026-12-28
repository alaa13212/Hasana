using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class DepartedGoalOwners(HasanaDbContext db, IGoalActivityLog activity) : IDepartedGoalOwners
{
    public async Task<bool> ClearAsync(IReadOnlyList<long> personIds, IReadOnlyList<long> movedTeamIds, CancellationToken cancellationToken)
    {
        long[] changedIds = personIds.ToArray();
        TeamTree tree = await db.ReadChangedTeamTreeAsync(cancellationToken);
        long[] reachedTeamIds = movedTeamIds.SelectMany(tree.SelfAndBelow).Distinct().ToArray();
        await db.HoldPeopleAsync(changedIds, cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM goals WHERE owner_id = ANY({changedIds}) OR (owner_id IS NOT NULL AND team_id = ANY({reachedTeamIds})) ORDER BY id FOR NO KEY UPDATE", cancellationToken);
        List<Goal> owned = await db.Goals.IgnoreQueryFilters()
            .Where(goal => goal.OwnerId != null && (changedIds.Contains(goal.OwnerId.Value) || (goal.TeamId != null && reachedTeamIds.Contains(goal.TeamId.Value))))
            .ToListAsync(cancellationToken);
        if (owned.Count == 0)
            return false;

        long[] ownerIds = owned.Select(goal => goal.OwnerId!.Value).Distinct().ToArray();
        Dictionary<long, Person> owners = await db.People.Where(person => ownerIds.Contains(person.Id)).ToDictionaryAsync(person => person.Id, cancellationToken);
        ILookup<long, TeamMembership> held = (await db.ReadMembershipsAsync(ownerIds, cancellationToken)).ToLookup(membership => membership.PersonId);
        bool hasCleared = false;
        foreach (Goal goal in owned)
        {
            Person owner = owners[goal.OwnerId!.Value];
            if (!owner.IsDeactivated && new GoalRights(tree, WorkspaceStanding.Of(owner, held[owner.Id])).CanOwn(goal.TeamId))
                continue;

            activity.RecordByHasana(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.OwnerChanged, FromOwnerId = owner.Id });
            goal.OwnerId = null;
            hasCleared = true;
        }

        return hasCleared;
    }
}
