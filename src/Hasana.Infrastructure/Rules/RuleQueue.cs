using Hasana.Application.Jobs;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleQueue(HasanaDbContext db, IJobQueue jobs) : IRuleQueue
{
    public async Task AddAsync(IReadOnlyCollection<RuleStart> starts, RuleCause cause, CancellationToken cancellationToken)
    {
        if (starts.Count == 0)
            return;

        long[] taskIds = starts.Select(start => start.TaskId).Distinct().ToArray();
        Dictionary<long, long> owners = await db.Tasks.Where(task => taskIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, task => task.ProjectId, cancellationToken);
        foreach (IGrouping<long, RuleStart> task in starts.GroupBy(start => start.TaskId).OrderBy(task => task.Key))
        {
            long[] ruleIds = task.Select(start => start.Rule)
                .OrderByDescending(rule => owners.TryGetValue(task.Key, out long ownerId) && rule.ProjectId == ownerId).ThenBy(rule => rule.ProjectId).ThenBy(rule => rule.Position)
                .Select(rule => rule.Id).ToArray();
            RuleDateRun[] dateRuns = task.Select(start => start.DateRun).OfType<RuleDateRun>().ToArray();
            RuleProgress progress = new() { Id = Guid.NewGuid() };
            db.RuleProgress.Add(progress);
            await jobs.EnqueueAsync(new RunRules(task.Key, ruleIds, cause with { Id = cause.Id ?? progress.Id }, progress.Id) { DateRuns = dateRuns }, cancellationToken);
        }
    }
}
