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

    public async Task MoveAsync(long fromId, long toId, CancellationToken cancellationToken)
    {
        List<long> moving = await db.RelatedTasks.Where(link => link.TaskId == fromId).Select(link => link.RelatedId).ToListAsync(cancellationToken);
        HashSet<long> kept = (await db.RelatedTasks.Where(link => link.TaskId == toId).Select(link => link.RelatedId).ToListAsync(cancellationToken)).ToHashSet();
        foreach (long otherId in moving)
        {
            await UnrelateAsync(fromId, otherId, cancellationToken);
            if (kept.Count >= RelatedTask.MAX_PER_TASK || kept.Contains(otherId) || await IsKinAsync(toId, otherId, cancellationToken))
                continue;

            kept.Add(otherId);
            await RelateAsync(toId, otherId, cancellationToken);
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

    /// <summary>Records <paramref name="change" /> in the activity of both of its tasks, each naming the other.</summary>
    private async Task RecordAsync(LinkChange change, CancellationToken cancellationToken)
    {
        Dictionary<long, string> names = await db.Tasks.IgnoreQueryFilters().Where(task => task.Id == change.TaskId || task.Id == change.OtherId)
            .ToDictionaryAsync(task => task.Id, task => task.Name, cancellationToken);
        activity.RecordAll([change.TaskId], new ActivityChange(change.Kind, To: names[change.OtherId], TargetId: change.OtherId));
        activity.RecordAll([change.OtherId], new ActivityChange(change.Kind, To: names[change.TaskId], TargetId: change.TaskId));
    }

    /// <summary>An addition or removal of the link of two tasks.</summary>
    private readonly record struct LinkChange(ActivityKind Kind, long TaskId, long OtherId);
}
