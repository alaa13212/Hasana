using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.MyWork;
using Hasana.Domain.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Dependencies;

internal sealed class DependencyLinks(HasanaDbContext db, IWorkChanges changes, INoticeProducer notices, IMyTaskPlaces places, IOwedAnswers owedAnswers, ILiveReach reach) : IDependencyLinks
{
    public async Task ReleaseAsync(TaskItem closed, StatusChange? record, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> waiting = OpenDependentsOf(closed.Id);
        if (!await waiting.AnyAsync(cancellationToken))
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        await db.HoldDependenciesAsync(cancellationToken);
        List<TaskItem> dependents = await waiting.AsNoTracking().OrderBy(task => task.Id).ToListAsync(cancellationToken);
        HashSet<long> free = (await waiting.Where(TaskWaits.IS_WAITING_ON_A_PERSON.Not()).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        if (record is { IsNoticeHeld: true })
            record.HeldReleasedTaskIds = dependents.Select(dependent => dependent.Id).ToArray();
        else
            await notices.ProduceBlockingTaskCompletedAsync(dependents, cancellationToken);

        WaitingAnswers owed = await owedAnswers.ReadOwedAsync(free, cancellationToken);
        foreach (TaskItem dependent in dependents)
        {
            if (free.Contains(dependent.Id) && !dependent.IsWithLeads(owed.LeadsAskingOn(dependent.Id)) && await places.BringBackAsync(dependent, cancellationToken) is { } moved)
                record?.MovedPlaces.Add(moved);
        }
    }

    public async Task TellReleasedAsync(IReadOnlyList<StatusChange> released, CancellationToken cancellationToken)
    {
        HashSet<(long BlockingId, long BlockedId)> held = released.SelectMany(change => change.HeldReleasedTaskIds, (change, blockedId) => (change.TaskId, blockedId)).ToHashSet();
        if (held.Count == 0)
            return;

        long[] blockingIds = held.Select(link => link.BlockingId).Distinct().ToArray();
        long[] blockedIds = held.Select(link => link.BlockedId).Distinct().ToArray();
        List<Dependency> links = await db.Dependencies.AsNoTracking().Include(link => link.BlockedTask).Where(Dependency.IS_FINISH_TO_START)
            .Where(link => blockingIds.Contains(link.BlockingTaskId) && blockedIds.Contains(link.BlockedTaskId) && link.BlockedTask.ClosedAt == null)
            .OrderBy(link => link.BlockedTaskId).ToListAsync(cancellationToken);
        await notices.ProduceBlockingTaskCompletedAsync(links.Where(link => held.Contains((link.BlockingTaskId, link.BlockedTaskId))).Select(link => link.BlockedTask).DistinctBy(task => task.Id).ToList(), cancellationToken);
    }

    public async Task HoldAgainAsync(TaskItem reopened, StatusChange? record, CancellationToken cancellationToken)
    {
        List<TaskItem> dependents = await OpenDependentsOf(reopened.Id).AsNoTracking().OrderBy(task => task.Id).ToListAsync(cancellationToken);
        IReadOnlyList<MovedTaskPlace> unmarked = await places.ForgetBackAsync(dependents, cancellationToken);
        record?.MovedPlaces.AddRange(unmarked);
    }

    public async Task<DependencyFault> CheckNewAsync(long blockingTaskId, long blockedTaskId, CancellationToken cancellationToken)
    {
        Dependency candidate = new() { BlockingTaskId = blockingTaskId, BlockedTaskId = blockedTaskId };
        return (await ReadRoomAsync([candidate], cancellationToken)).FaultOf(candidate);
    }

    public async Task<DependencyRoom> ReadRoomAsync(IReadOnlyCollection<Dependency> candidates, CancellationToken cancellationToken)
    {
        await db.HoldDependenciesAsync(cancellationToken);
        long[] blockingIds = candidates.Select(link => link.BlockingTaskId).Distinct().ToArray();
        long[] blockedIds = candidates.Select(link => link.BlockedTaskId).Distinct().ToArray();
        List<Reach> reached = await db.Database.SqlQuery<Reach>($"""
            WITH RECURSIVE downstream(root, id) AS (
                SELECT blocking_task_id, blocked_task_id FROM dependencies WHERE blocking_task_id = ANY({blockedIds})
                UNION
                SELECT downstream.root, link.blocked_task_id FROM dependencies link JOIN downstream ON link.blocking_task_id = downstream.id)
            SELECT root AS from_id, id AS to_id FROM downstream WHERE id = ANY({blockingIds})
            """).ToListAsync(cancellationToken);
        long[] taskIds = blockingIds.Union(blockedIds).ToArray();
        Dictionary<long, int> counts = await db.Dependencies.Where(link => taskIds.Contains(link.BlockingTaskId)).Select(link => link.BlockingTaskId)
            .Concat(db.Dependencies.Where(link => taskIds.Contains(link.BlockedTaskId)).Select(link => link.BlockedTaskId))
            .GroupBy(id => id).Select(links => new { TaskId = links.Key, Count = links.Count() })
            .ToDictionaryAsync(task => task.TaskId, task => task.Count, cancellationToken);
        return new DependencyRoom(reached.ToLookup(pair => pair.FromId, pair => pair.ToId), counts);
    }

    public async Task RemoveOfAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        IQueryable<Dependency> links = db.Dependencies.Where(link => taskIds.Contains(link.BlockingTaskId) || taskIds.Contains(link.BlockedTaskId));
        List<Dependency> removed = await links.AsNoTracking().ToListAsync(cancellationToken);
        if (removed.Count == 0)
            return;

        long[] blockedIds = removed.Select(link => link.BlockedTaskId).Distinct().ToArray();
        IEnumerable<LiveItem> tasks = removed.Select(link => link.BlockingTaskId).Union(blockedIds).Select(id => new LiveItem(LiveItemKind.Task, id));
        await changes.DeleteInBulkAsync(links, [.. tasks, .. await reach.ProjectsListingAsync(db, blockedIds, cancellationToken)], cancellationToken);
    }

    public async Task MoveAsync(MergeChange merge, CancellationToken cancellationToken)
    {
        (long fromTaskId, long toTaskId) = (merge.TaskId, merge.OriginalId);
        List<Dependency> moving = await db.Dependencies.AsNoTracking().Where(link => link.BlockingTaskId == fromTaskId || link.BlockedTaskId == fromTaskId)
            .OrderBy(link => link.BlockingTaskId).ThenBy(link => link.BlockedTaskId).ToListAsync(cancellationToken);
        if (moving.Count == 0)
            return;

        await RemoveOfAsync([fromTaskId], cancellationToken);
        merge.RemovedDependencies.AddRange(moving.Select(MovedDependency.From));
        foreach (Dependency link in moving)
        {
            long blockingId = link.BlockingTaskId == fromTaskId ? toTaskId : link.BlockingTaskId;
            long blockedId = link.BlockedTaskId == fromTaskId ? toTaskId : link.BlockedTaskId;
            Dependency moved = new() { BlockingTaskId = blockingId, BlockedTaskId = blockedId, Type = link.Type };
            if (await CanKeepAsync(moved, cancellationToken))
            {
                db.Dependencies.Add(moved);
                merge.AddedDependencies.Add(MovedDependency.From(moved));
            }

            await changes.SaveSoFarAsync(cancellationToken);
        }

        long[] gainedIds = merge.AddedDependencies.Select(link => link.BlockedTaskId).ToArray();
        IQueryable<TaskItem> nowBlocked = db.Tasks.AsNoTracking().Where(task => gainedIds.Contains(task.Id)).Where(TaskWaits.IS_BLOCKED);
        merge.MovedPlaces.AddRange(await places.ForgetBackAsync(await nowBlocked.OrderBy(task => task.Id).ToListAsync(cancellationToken), cancellationToken));
    }

    public async Task MoveBackAsync(MergeChange merge, CancellationToken cancellationToken)
    {
        List<Dependency> ofOriginal = await db.Dependencies.Where(link => link.BlockingTaskId == merge.OriginalId || link.BlockedTaskId == merge.OriginalId).ToListAsync(cancellationToken);
        db.Dependencies.RemoveRange(ofOriginal.Where(link => merge.AddedDependencies.Any(added => added.BlockingTaskId == link.BlockingTaskId && added.BlockedTaskId == link.BlockedTaskId)));
        await changes.SaveSoFarAsync(cancellationToken);
        long[] linkedIds = merge.InvolvedTaskIds;
        HashSet<long> kept = (await db.Tasks.IgnoreQueryFilters().Where(task => linkedIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach (MovedDependency removed in merge.RemovedDependencies.Where(link => kept.Contains(link.BlockingTaskId) && kept.Contains(link.BlockedTaskId)))
        {
            Dependency link = new() { BlockingTaskId = removed.BlockingTaskId, BlockedTaskId = removed.BlockedTaskId, Type = removed.Type };
            if (!await CanKeepAsync(link, cancellationToken))
                throw new RefusedException(Refusal.UndoChangedSince);

            db.Dependencies.Add(link);
            await changes.SaveSoFarAsync(cancellationToken);
        }
    }

    private IQueryable<TaskItem> OpenDependentsOf(long blockingTaskId) =>
        db.Tasks.Where(task => task.ClosedAt == null
                               && task.LinksToBlockingTasks.AsQueryable().Where(Dependency.IS_FINISH_TO_START).Any(link => link.BlockingTaskId == blockingTaskId));

    /// <summary>Whether <paramref name="candidate" /> is new and may be added.</summary>
    private async Task<bool> CanKeepAsync(Dependency candidate, CancellationToken cancellationToken) =>
        !await db.Dependencies.AnyAsync(link => link.BlockingTaskId == candidate.BlockingTaskId && link.BlockedTaskId == candidate.BlockedTaskId, cancellationToken)
        && await CheckNewAsync(candidate.BlockingTaskId, candidate.BlockedTaskId, cancellationToken) == DependencyFault.None;

    /// <summary>A task that waits, directly or through others, on another.</summary>
    private sealed record Reach(long FromId, long ToId);
}
