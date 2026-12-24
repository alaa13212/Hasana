using Hasana.Application.Rules;
using Hasana.Application.Visibility;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleRunReader(HasanaDbContext db, IVisibility visibility, TimeProvider clock) : IRuleRunReader
{
    /// <summary>The runs still kept.</summary>
    private IQueryable<RuleRun> Kept
    {
        get
        {
            DateTimeOffset since = RuleRun.KeptSince(clock.GetUtcNow());
            return db.RuleRuns.AsNoTracking().Where(run => run.At >= since);
        }
    }

    public async Task<IReadOnlyDictionary<long, RecentRuns>> ReadRecentAsync(long projectId, CancellationToken cancellationToken)
    {
        IQueryable<RuleRun> kept = Kept;
        return (await db.Rules.Standing().Where(rule => rule.ProjectId == projectId).Select(rule => new
        {
            rule.Id,
            Count = kept.Count(run => run.RuleId == rule.Id),
            Last = kept.Where(run => run.RuleId == rule.Id).OrderByDescending(run => run.At).ThenByDescending(run => run.Id)
                .Select(run => new { run.At, HasSkipped = run.Actions.Any(action => action.SkippedFor != null) }).FirstOrDefault(),
        }).ToListAsync(cancellationToken))
            .Where(rule => rule.Last is not null)
            .ToDictionary(rule => rule.Id, rule => new RecentRuns(rule.Last!.At, rule.Last.HasSkipped, rule.Count));
    }

    public async Task<RuleRunList> ReadAsync(RuleRunsQuery query, CancellationToken cancellationToken)
    {
        IQueryable<RuleRun> all = Kept.Where(run => run.RuleId == query.RuleId);
        List<RuleRun> runs = await all.Include(run => run.Actions).Include(run => run.SetOffBy).Include(run => run.SetOffByRule)
            .OrderByDescending(run => run.At).ThenByDescending(run => run.Id).Take(Math.Clamp(query.Pages, 1, RuleRunsQuery.MAX_PAGES) * RuleRunsQuery.PAGE_SIZE).ToListAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, RuleRunTask> tasks = await ReadTasksAsync(scope, runs.Select(run => run.TaskId).Distinct().ToArray(), cancellationToken);
        IReadOnlySet<long> known = await db.ReadKnownRulesAsync(scope, runs.Select(run => run.SetOffByRuleId), cancellationToken);
        return new RuleRunList(await all.CountAsync(cancellationToken),
            runs.Select(run => RuleRunView.From(run, new RuleRunReadout(tasks.GetValueOrDefault(run.TaskId, RuleRunTask.PRIVATE), run.SetOffByRuleId is { } ruleId && known.Contains(ruleId)))).ToList());
    }

    /// <summary>Those of the tasks with <paramref name="taskIds" /> that <paramref name="scope" /> may read, or might before they were deleted.</summary>
    private async Task<Dictionary<long, RuleRunTask>> ReadTasksAsync(ReadScope scope, long[] taskIds, CancellationToken cancellationToken)
    {
        Dictionary<long, RuleRunTask> tasks = (await db.ReadTaskPagesAsync(scope, taskIds, cancellationToken))
            .ToDictionary(page => page.Id, page => RuleRunTask.Readable(page.Id, page.Name) with { PageProjectId = page.PageProjectId });
        List<long> deleted = await db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id) && task.DeletedAt != null).Where(scope.Tasks).Select(task => task.Id).ToListAsync(cancellationToken);
        foreach (long taskId in deleted)
            tasks[taskId] = RuleRunTask.Deleted(taskId);

        return tasks;
    }
}
