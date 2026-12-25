using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class TaskRemoval(HasanaDbContext db, IWorkChanges changes, ILiveReach reach, IRuleGoneNames ruleNames, IJobQueue jobs) : ITaskRemoval
{
    public async Task RemoveAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        string[] keys = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.TaskId != null && taskIds.Contains(attachment.TaskId.Value) && attachment.StorageKey != null)
            .Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
        await ruleNames.KeepTasksAsync(taskIds, cancellationToken);
        IReadOnlyList<LiveItem> ruleRuns = await reach.RuleRunsAsync(db.RuleRuns.Where(run => taskIds.Contains(run.TaskId)), cancellationToken);
        var depths = await db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id)).Select(task => new { task.Id, Depth = task.Ancestors.Count }).ToListAsync(cancellationToken);
        foreach (IGrouping<int, long> level in depths.GroupBy(task => task.Depth, task => task.Id).OrderByDescending(group => group.Key))
        {
            long[] ids = level.ToArray();
            await changes.DeleteInBulkAsync(db.Tasks.IgnoreQueryFilters().Where(task => ids.Contains(task.Id)), ids.Select(id => new LiveItem(LiveItemKind.Task, id)).ToList(), cancellationToken);
        }

        reach.Record(db, ruleRuns);
        await ReleaseAsync(keys, cancellationToken);
    }

    public async Task ReleaseAsync(string[] keys, CancellationToken cancellationToken)
    {
        foreach (string key in keys)
            await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
    }
}
