using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted goals.</summary>
internal sealed class GoalDeletions(HasanaDbContext db, IWorkChanges changes, ITaskRemoval removal, IGoalActivityLog activity, TimeProvider clock) : IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.Goal;

    private IQueryable<Goal> Deleted => db.Goals.IgnoreQueryFilters().Where(goal => goal.DeletedAt != null);

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await Deleted.AsNoTracking()
            .Select(goal => new { goal.Id, goal.Name, Within = goal.Team == null ? null : goal.Team.Name, goal.DeletedBy, DeletedAt = goal.DeletedAt!.Value })
            .ToListAsync(cancellationToken);
        return rows.Select(row => DeletedItem.From(Kind, new DeletedReadout(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt))).ToList();
    }

    public Task RestoreAsync(long id, CancellationToken cancellationToken) =>
        db.ChangeHoldingGoalAsync(id, async () =>
        {
            await db.HoldGoalNestingAsync(cancellationToken);
            Goal goal = await Deleted.SingleOrDefaultAsync(item => item.Id == id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            activity.Record(new GoalActivity { GoalId = id, Kind = GoalActivityKind.Restored });
            await DropCirclesAsync(id, cancellationToken);
            goal.Restore();
            goal.StartReminders(clock.GetUtcNow());
            await changes.SaveSoFarAsync(cancellationToken);
        });

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        bool isPurged = false;
        await db.ChangeHoldingGoalAsync(target.Id, async () =>
        {
            IQueryable<Goal> rows = Deleted.Where(goal => goal.Id == target.Id && (target.OlderThan == null || goal.DeletedAt <= target.OlderThan));
            isPurged = await rows.AnyAsync(cancellationToken);
            if (!isPurged)
                return;

            await removal.ReleaseAsync(await db.Attachments.IgnoreQueryFilters().Where(picture => picture.GoalId == target.Id).Select(picture => picture.StorageKey!).ToArrayAsync(cancellationToken), cancellationToken);
            await changes.DeleteInBulkAsync(rows, [LiveItem.GoalList, new LiveItem(LiveItemKind.Goal, target.Id)], cancellationToken);
        });
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await Deleted.Where(goal => goal.DeletedAt <= cutOff).Select(goal => goal.Id).ToListAsync(cancellationToken);

    /// <summary>Removes each connection of the deleted goal with <paramref name="goalId" /> that would close a circle with one made before it once the goal is back.</summary>
    private async Task DropCirclesAsync(long goalId, CancellationToken cancellationToken)
    {
        List<ClosingPair> pairs = await ClosingPairsOf(goalId).ToListAsync(cancellationToken);
        if (pairs.Count == 0)
            return;

        long[] parentIds = pairs.Select(pair => pair.ParentId).ToArray();
        long[] subgoalIds = pairs.Select(pair => pair.SubgoalId).ToArray();
        List<GoalConnection> connections = await db.GoalConnections.IgnoreQueryFilters()
            .Where(connection => (connection.SubgoalId == goalId && parentIds.Contains(connection.GoalId)) || (connection.GoalId == goalId && connection.SubgoalId != null && subgoalIds.Contains(connection.SubgoalId.Value)))
            .OrderBy(connection => connection.Id).ToListAsync(cancellationToken);
        HashSet<long> keptParentIds = new();
        HashSet<long> keptSubgoalIds = new();
        foreach (GoalConnection connection in connections)
        {
            bool isParent = connection.SubgoalId == goalId;
            bool isClosing = isParent
                ? pairs.Any(pair => pair.ParentId == connection.GoalId && keptSubgoalIds.Contains(pair.SubgoalId))
                : pairs.Any(pair => pair.SubgoalId == connection.SubgoalId && keptParentIds.Contains(pair.ParentId));
            if (isClosing)
            {
                db.GoalConnections.Remove(connection);
                activity.RecordByHasana(GoalActivity.About(connection, GoalActivityKind.ItemDisconnected));
            }
            else if (isParent)
                keptParentIds.Add(connection.GoalId);
            else
                keptSubgoalIds.Add(connection.SubgoalId!.Value);
        }
    }

    /// <summary>The goals above the deleted goal with <paramref name="goalId" />, each with every goal under it that is above that one, or is that one, by way of goals that stand.</summary>
    private IQueryable<ClosingPair> ClosingPairsOf(long goalId) =>
        db.Database.SqlQuery<ClosingPair>($"""
            WITH RECURSIVE above(parent_id, id) AS (
                SELECT connection.goal_id, connection.goal_id FROM goal_connections connection
                JOIN goals goal ON goal.id = connection.goal_id AND goal.deleted_at IS NULL
                WHERE connection.subgoal_id = {goalId}
                UNION
                SELECT above.parent_id, connection.goal_id FROM above
                JOIN goal_connections connection ON connection.subgoal_id = above.id
                JOIN goals goal ON goal.id = connection.goal_id AND goal.deleted_at IS NULL)
            SELECT above.parent_id, above.id AS subgoal_id FROM above
            JOIN goal_connections connection ON connection.goal_id = {goalId} AND connection.subgoal_id = above.id
            """);

    /// <summary>A goal directly above another and one directly under it that is that same goal or sits above it: a pair whose connections close a circle.</summary>
    private sealed record ClosingPair(long ParentId, long SubgoalId);
}
