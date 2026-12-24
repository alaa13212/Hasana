using Hasana.Application.Jobs;
using Hasana.Application.Rules;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleRuns(HasanaDbContext db, IJobQueue jobs) : IRuleRuns
{
    public async Task QueueAsync(IReadOnlyCollection<RuleStart> starts, Maker setOffBy, CancellationToken cancellationToken)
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
            await jobs.EnqueueAsync(new RunRules(task.Key, ruleIds, setOffBy, progress.Id) { DateRuns = dateRuns }, cancellationToken);
        }
    }
}
