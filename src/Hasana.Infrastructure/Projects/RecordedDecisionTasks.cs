using Hasana.Application.Decisions;
using Hasana.Domain.Activity;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class RecordedDecisionTasks(HasanaDbContext db) : IRecordedDecisionTasks
{
    /// <summary>How many merges in a row a link follows; a chain longer than this ends at the task it reached.</summary>
    private const int MAX_MERGES = 10;

    public async Task<LinkedTasks> ReadAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return new LinkedTasks(new Dictionary<long, long>(), new Dictionary<long, RecordedDecisionTaskView>());

        Dictionary<long, long> survivors = await SurvivorsAsync(taskIds, cancellationToken);
        long[] survivorIds = taskIds.Select(taskId => survivors.GetValueOrDefault(taskId, taskId)).Distinct().ToArray();
        Dictionary<long, RecordedDecisionTaskView> views = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => survivorIds.Contains(task.Id))
            .ToDictionaryAsync(task => task.Id, RecordedDecisionTaskView.From, cancellationToken);
        long[] readable = views.Keys.ToArray();
        List<long> unreadable = await db.Tasks.Where(task => survivorIds.Contains(task.Id) && !readable.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken);
        foreach (long taskId in unreadable)
            views[taskId] = RecordedDecisionTaskView.Private;

        return new LinkedTasks(survivors, views);
    }

    public async Task<IReadOnlyList<long>> MergedIntoAsync(long taskId, CancellationToken cancellationToken)
    {
        List<long> merged = [];
        long[] reached = [taskId];
        for (int step = 0; step < MAX_MERGES && reached.Length > 0; step++)
        {
            long[] targets = reached;
            reached = (await db.TaskActivities.Where(entry => entry.Kind == ActivityKind.MergedInto && entry.TargetId != null && targets.Contains(entry.TargetId.Value))
                    .Select(entry => entry.TaskId).Distinct().ToListAsync(cancellationToken))
                .Where(id => id != taskId && !merged.Contains(id)).ToArray();
            merged.AddRange(reached);
        }

        return merged;
    }

    /// <summary>For each of <paramref name="taskIds" /> merged as a duplicate, the task it merged into, following later merges of that task.</summary>
    private async Task<Dictionary<long, long>> SurvivorsAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        Dictionary<long, long> survivors = new();
        Dictionary<long, long> into = new();
        long[] asked = taskIds.Distinct().ToArray();
        for (int step = 0; step < MAX_MERGES && asked.Length > 0; step++)
        {
            long[] next = asked;
            var merges = await db.TaskActivities.Where(entry => entry.Kind == ActivityKind.MergedInto && entry.TargetId != null && next.Contains(entry.TaskId))
                .OrderBy(entry => entry.Id)
                .Select(entry => new { entry.TaskId, TargetId = entry.TargetId!.Value })
                .ToListAsync(cancellationToken);
            foreach (var merge in merges)
                into[merge.TaskId] = merge.TargetId;

            asked = merges.Select(merge => merge.TargetId).Where(id => !into.ContainsKey(id) && !taskIds.Contains(id)).Distinct().ToArray();
        }

        foreach (long taskId in taskIds)
        {
            long survivor = taskId;
            for (int step = 0; step < MAX_MERGES && into.TryGetValue(survivor, out long next); step++)
                survivor = next;

            if (survivor != taskId)
                survivors[taskId] = survivor;
        }

        return survivors;
    }
}
