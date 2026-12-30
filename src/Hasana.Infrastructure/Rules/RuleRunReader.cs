using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Visibility;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Search;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleRunReader(HasanaDbContext db, IVisibility visibility, IRuleActionParts parts, IStaleConditions stale, IRuleConditions conditions, ISearchNamer namer, TimeProvider clock) : IRuleRunReader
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

    public async Task<IReadOnlyDictionary<long, RecentRuns>> ReadRecentAsync(RuleHolder holder, CancellationToken cancellationToken)
    {
        IQueryable<RuleRun> kept = Kept;
        return (await db.Rules.Of(holder).Select(rule => new
        {
            rule.Id,
            Count = kept.Count(run => run.RuleId == rule.Id),
            Last = kept.Include(run => run.Actions).Where(run => run.RuleId == rule.Id).OrderByDescending(run => run.At).ThenByDescending(run => run.Id).FirstOrDefault(),
        }).ToListAsync(cancellationToken))
            .Where(rule => rule.Last is not null)
            .ToDictionary(rule => rule.Id, rule => RecentRuns.From(rule.Last!, rule.Count));
    }

    public async Task<RuleRunList> ReadAsync(RuleRunsQuery query, RuleHolder holder, CancellationToken cancellationToken)
    {
        IQueryable<RuleRun> all = Kept.Where(run => run.RuleId == query.RuleId);
        List<RuleRun> runs = await all.Include(run => run.Actions).Include(run => run.SetOffBy).Include(run => run.SetOffByRule)
            .OrderByDescending(run => run.At).ThenByDescending(run => run.Id).Take(Math.Clamp(query.Pages, 1, RuleRunsQuery.MAX_PAGES) * RuleRunsQuery.PAGE_SIZE).ToListAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, RuleRunTask> tasks = await ReadTasksAsync(scope, runs.Select(run => run.TaskId).Distinct().ToArray(), cancellationToken);
        IReadOnlySet<long> known = await db.ReadKnownRulesAsync(scope, runs.Select(run => run.SetOffByRuleId), cancellationToken);
        List<RuleRunView> views = runs.Select(run => RuleRunView.From(run, new RuleRunReadout(tasks.GetValueOrDefault(run.TaskId, RuleRunTask.PRIVATE), run.SetOffByRuleId is { } ruleId && known.Contains(ruleId))
        {
            Route = run.Route is { } route ? RuleRouteView.From(route) : null,
        })).ToList();
        FilterGroup passed = new() { Groups = views.SelectMany(run => run.Route?.Taken ?? []).Select(step => step.Conditions).OfType<FilterGroup>().ToList() };
        await stale.MarkAsync(passed, new ThingBounds(null, holder.ProjectId), cancellationToken);
        if (holder.IsIntake)
            await conditions.HideAsync(new Dictionary<long, FilterGroup> { [query.RuleId] = passed }, cancellationToken);

        List<RuleEffect> effects = views.SelectMany(run => run.Actions).Select(action => action.Effect).OfType<RuleEffect>().ToList();
        return new RuleRunList(await all.CountAsync(cancellationToken), views, await parts.ReadNamesAsync(effects, cancellationToken),
            await namer.NameAsync(new SearchNameForm { Where = passed }, scope, cancellationToken));
    }

    /// <summary>Those of the tasks with <paramref name="taskIds" /> that <paramref name="scope" /> may read, or might before they were deleted.</summary>
    private async Task<Dictionary<long, RuleRunTask>> ReadTasksAsync(ReadScope scope, long[] taskIds, CancellationToken cancellationToken)
    {
        Dictionary<long, RuleRunTask> tasks = (await db.ReadTaskPagesAsync(scope, taskIds, cancellationToken))
            .ToDictionary(page => page.Id, page => RuleRunTask.Readable(page, page.PageProjectId));
        List<long> deleted = await db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id) && task.DeletedAt != null).Where(scope.Tasks).Select(task => task.Id).ToListAsync(cancellationToken);
        foreach (long taskId in deleted)
            tasks[taskId] = RuleRunTask.Deleted(taskId);

        return tasks;
    }
}
