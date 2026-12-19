using Hasana.Application.LiveUpdates;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Dependencies;

internal sealed class DependencyLinks(HasanaDbContext db, IWorkChanges changes) : IDependencyLinks
{
    public async Task<bool> WouldCircleAsync(long blockingTaskId, long blockedTaskId, CancellationToken cancellationToken)
    {
        if (blockingTaskId == blockedTaskId)
            return true;

        await db.HoldDependenciesAsync(cancellationToken);
        return await db.Database.SqlQuery<bool>($"""
            WITH RECURSIVE downstream(id) AS (
                SELECT blocked_task_id FROM dependencies WHERE blocking_task_id = {blockedTaskId}
                UNION
                SELECT link.blocked_task_id FROM dependencies link JOIN downstream ON link.blocking_task_id = downstream.id)
            SELECT EXISTS (SELECT 1 FROM downstream WHERE id = {blockingTaskId}) AS "Value"
            """).SingleAsync(cancellationToken);
    }

    public Task<int> CountOfAsync(long taskId, CancellationToken cancellationToken) =>
        db.Dependencies.CountAsync(link => link.BlockingTaskId == taskId || link.BlockedTaskId == taskId, cancellationToken);

    public async Task RemoveOfAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        IQueryable<Dependency> links = db.Dependencies.Where(link => taskIds.Contains(link.BlockingTaskId) || taskIds.Contains(link.BlockedTaskId));
        long[] reached = await links.Select(link => link.BlockingTaskId).Concat(links.Select(link => link.BlockedTaskId)).Distinct().ToArrayAsync(cancellationToken);
        if (reached.Length > 0)
            await changes.DeleteInBulkAsync(links, reached.Select(id => new LiveItem(LiveItemKind.Task, id)).ToList(), cancellationToken);
    }

    public async Task MoveAsync(long fromTaskId, long toTaskId, CancellationToken cancellationToken)
    {
        List<Dependency> moving = await db.Dependencies.AsNoTracking().Where(link => link.BlockingTaskId == fromTaskId || link.BlockedTaskId == fromTaskId)
            .OrderBy(link => link.BlockingTaskId).ThenBy(link => link.BlockedTaskId).ToListAsync(cancellationToken);
        if (moving.Count == 0)
            return;

        await RemoveOfAsync([fromTaskId], cancellationToken);
        foreach (Dependency link in moving)
        {
            long blockingId = link.BlockingTaskId == fromTaskId ? toTaskId : link.BlockingTaskId;
            long blockedId = link.BlockedTaskId == fromTaskId ? toTaskId : link.BlockedTaskId;
            Dependency moved = new() { BlockingTaskId = blockingId, BlockedTaskId = blockedId, Type = link.Type };
            if (await CanKeepAsync(moved, toTaskId, cancellationToken))
                db.Dependencies.Add(moved);

            await changes.SaveSoFarAsync(cancellationToken);
        }
    }

    /// <summary>Whether <paramref name="candidate" />, which gives <paramref name="survivorId" /> one more dependency, is new, within the limit and no circle.</summary>
    private async Task<bool> CanKeepAsync(Dependency candidate, long survivorId, CancellationToken cancellationToken) =>
        candidate.BlockingTaskId != candidate.BlockedTaskId
        && !await db.Dependencies.AnyAsync(link => link.BlockingTaskId == candidate.BlockingTaskId && link.BlockedTaskId == candidate.BlockedTaskId, cancellationToken)
        && await CountOfAsync(survivorId, cancellationToken) < Dependency.MAX_PER_TASK
        && !await WouldCircleAsync(candidate.BlockingTaskId, candidate.BlockedTaskId, cancellationToken);
}
