using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class RelatedTaskLinks(HasanaDbContext db, IWorkChanges changes, IActivityLog activity) : IRelatedTaskLinks
{
    public async Task<Refusal?> CheckAsync(long taskId, long otherId, CancellationToken cancellationToken)
    {
        if (await IsKinAsync(taskId, otherId, cancellationToken))
            return Refusal.RelatedToOwnSubtask;

        if (await db.RelatedTasks.AnyAsync(link => link.TaskId == taskId && link.RelatedId == otherId, cancellationToken))
            return null;

        bool isFull = await db.RelatedTasks.CountAsync(link => link.TaskId == taskId, cancellationToken) >= RelatedTask.MAX_PER_TASK
                      || await db.RelatedTasks.CountAsync(link => link.TaskId == otherId, cancellationToken) >= RelatedTask.MAX_PER_TASK;
        return isFull ? Refusal.RelatedLimitReached : null;
    }

    public async Task RelateAsync(long taskId, long otherId, CancellationToken cancellationToken)
    {
        if (await db.RelatedTasks.AnyAsync(link => link.TaskId == taskId && link.RelatedId == otherId, cancellationToken))
            return;

        db.RelatedTasks.AddRange(new RelatedTask { TaskId = taskId, RelatedId = otherId }, new RelatedTask { TaskId = otherId, RelatedId = taskId });
        await RecordAsync(new LinkChange(ActivityKind.RelatedTaskAdded, taskId, otherId), cancellationToken);
    }

    public async Task UnrelateAsync(long taskId, long otherId, CancellationToken cancellationToken)
    {
        List<RelatedTask> links = await db.RelatedTasks.Where(link => (link.TaskId == taskId && link.RelatedId == otherId) || (link.TaskId == otherId && link.RelatedId == taskId))
            .ToListAsync(cancellationToken);
        if (links.Count == 0)
            return;

        db.RelatedTasks.RemoveRange(links);
        await RecordAsync(new LinkChange(ActivityKind.RelatedTaskRemoved, taskId, otherId), cancellationToken);
    }

    public async Task MergeAsync(MergeChange merge, CancellationToken cancellationToken)
    {
        (long duplicateId, long originalId) = (merge.TaskId, merge.OriginalId);
        List<RelatedTask> duplicateLinks = await db.RelatedTasks.Where(link => link.TaskId == duplicateId || link.RelatedId == duplicateId).ToListAsync(cancellationToken);
        long[] moving = duplicateLinks.Where(link => link.TaskId == duplicateId).Select(link => link.RelatedId).Order().ToArray();
        if (moving.Length == 0)
            return;

        HashSet<long> kept = (await db.RelatedTasks.Where(link => link.TaskId == originalId).Select(link => link.RelatedId).ToListAsync(cancellationToken)).ToHashSet();
        HashSet<long> kin = (await db.TaskAncestors.Where(above => (above.TaskId == originalId && moving.Contains(above.AncestorId)) || (above.AncestorId == originalId && moving.Contains(above.TaskId)))
            .Select(above => above.TaskId == originalId ? above.AncestorId : above.TaskId).ToListAsync(cancellationToken)).ToHashSet();
        long[] adding = moving.Where(id => id != originalId && !kept.Contains(id) && !kin.Contains(id)).Take(Math.Max(0, RelatedTask.MAX_PER_TASK - kept.Count)).ToArray();

        Dictionary<long, string> names = await NamesAsync([duplicateId, originalId, .. moving], cancellationToken);
        db.RelatedTasks.RemoveRange(duplicateLinks);
        foreach (long otherId in moving)
            Record(new LinkChange(ActivityKind.RelatedTaskRemoved, duplicateId, otherId), names);

        foreach (long otherId in adding)
        {
            db.RelatedTasks.AddRange(new RelatedTask { TaskId = originalId, RelatedId = otherId }, new RelatedTask { TaskId = otherId, RelatedId = originalId });
            Record(new LinkChange(ActivityKind.RelatedTaskAdded, originalId, otherId), names);
        }

        merge.RemovedRelatedIds = moving;
        merge.AddedRelatedIds = adding;
    }

    public async Task UndoMergeAsync(MergeChange merge, CancellationToken cancellationToken)
    {
        (long[] added, long originalId) = (merge.AddedRelatedIds, merge.OriginalId);
        db.RelatedTasks.RemoveRange(await db.RelatedTasks
            .Where(link => (link.TaskId == originalId && added.Contains(link.RelatedId)) || (link.RelatedId == originalId && added.Contains(link.TaskId)))
            .ToListAsync(cancellationToken));
        await changes.SaveSoFarAsync(cancellationToken);

        long[] missing = await db.Tasks.IgnoreQueryFilters()
            .Where(task => merge.RemovedRelatedIds.Contains(task.Id) && !db.RelatedTasks.Any(link => link.TaskId == merge.TaskId && link.RelatedId == task.Id))
            .Select(task => task.Id).ToArrayAsync(cancellationToken);
        foreach (long otherId in missing)
        {
            if (await CheckAsync(merge.TaskId, otherId, cancellationToken) is not null)
                throw new RefusedException(Refusal.UndoChangedSince);

            db.RelatedTasks.AddRange(new RelatedTask { TaskId = merge.TaskId, RelatedId = otherId }, new RelatedTask { TaskId = otherId, RelatedId = merge.TaskId });
        }
    }

    public async Task RelateAllAsync(IReadOnlyCollection<TaskPair> pairs, bool isRecorded, CancellationToken cancellationToken)
    {
        List<TaskPair> asked = pairs.Where(pair => pair.TaskId != pair.OtherId).Select(pair => pair.Unordered()).Distinct().ToList();
        if (asked.Count == 0)
            return;

        long[] involved = asked.SelectMany(pair => new[] { pair.TaskId, pair.OtherId }).Distinct().ToArray();
        HashSet<TaskPair> kin = (await db.TaskAncestors.Where(above => involved.Contains(above.TaskId) && involved.Contains(above.AncestorId))
            .Select(above => new TaskPair(above.TaskId, above.AncestorId)).ToListAsync(cancellationToken)).Select(pair => pair.Unordered()).ToHashSet();
        HashSet<TaskPair> related = (await db.RelatedTasks.Where(link => involved.Contains(link.TaskId) && involved.Contains(link.RelatedId))
            .Select(link => new TaskPair(link.TaskId, link.RelatedId)).ToListAsync(cancellationToken)).Select(pair => pair.Unordered()).ToHashSet();
        Dictionary<long, int> counts = await db.RelatedTasks.Where(link => involved.Contains(link.TaskId)).GroupBy(link => link.TaskId)
            .Select(links => new { TaskId = links.Key, Count = links.Count() }).ToDictionaryAsync(links => links.TaskId, links => links.Count, cancellationToken);
        Dictionary<long, string> names = isRecorded ? await NamesAsync(involved, cancellationToken) : [];
        foreach (TaskPair pair in asked.Where(pair => !kin.Contains(pair) && !related.Contains(pair)))
        {
            if (counts.GetValueOrDefault(pair.TaskId) >= RelatedTask.MAX_PER_TASK || counts.GetValueOrDefault(pair.OtherId) >= RelatedTask.MAX_PER_TASK)
                continue;

            db.RelatedTasks.AddRange(new RelatedTask { TaskId = pair.TaskId, RelatedId = pair.OtherId }, new RelatedTask { TaskId = pair.OtherId, RelatedId = pair.TaskId });
            counts[pair.TaskId] = counts.GetValueOrDefault(pair.TaskId) + 1;
            counts[pair.OtherId] = counts.GetValueOrDefault(pair.OtherId) + 1;
            if (isRecorded)
                Record(new LinkChange(ActivityKind.RelatedTaskAdded, pair.TaskId, pair.OtherId), names);
        }
    }

    public async Task RemoveAllAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        IQueryable<RelatedTask> links = db.RelatedTasks.Where(link => taskIds.Contains(link.TaskId) || taskIds.Contains(link.RelatedId));
        long[] losing = await links.Where(link => !taskIds.Contains(link.TaskId)).Select(link => link.TaskId).Distinct().ToArrayAsync(cancellationToken);
        await changes.DeleteInBulkAsync(links, losing.Select(id => new LiveItem(LiveItemKind.Task, id)).ToList(), cancellationToken);
    }

    /// <summary>Whether the tasks are one and the same or one is above the other, at any depth.</summary>
    private async Task<bool> IsKinAsync(long taskId, long otherId, CancellationToken cancellationToken) =>
        taskId == otherId
        || await db.TaskAncestors.AnyAsync(above => (above.TaskId == taskId && above.AncestorId == otherId) || (above.TaskId == otherId && above.AncestorId == taskId), cancellationToken);

    /// <summary>Records the change in the activity of both tasks, each naming the other.</summary>
    private async Task RecordAsync(LinkChange change, CancellationToken cancellationToken) =>
        Record(change, await NamesAsync([change.TaskId, change.OtherId], cancellationToken));

    private void Record(LinkChange change, Dictionary<long, string> names)
    {
        activity.RecordAll([change.TaskId], new ActivityChange(change.Kind, To: names[change.OtherId], TargetId: change.OtherId));
        activity.RecordAll([change.OtherId], new ActivityChange(change.Kind, To: names[change.TaskId], TargetId: change.TaskId));
    }

    private Task<Dictionary<long, string>> NamesAsync(long[] taskIds, CancellationToken cancellationToken) =>
        db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, task => task.Name, cancellationToken);

    /// <summary>An addition or removal of the link of two tasks.</summary>
    private readonly record struct LinkChange(ActivityKind Kind, long TaskId, long OtherId);
}
