using Hasana.Application.Jobs;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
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
        List<RunRules> queued = [];
        foreach (IGrouping<long, RuleStart> task in starts.GroupBy(start => start.TaskId).OrderBy(task => task.Key))
        {
            Rule[] rules = task.Select(start => start.Rule)
                .OrderBy(rule => rule.PersonId is not null).ThenBy(rule => rule.TeamId is not null).ThenByDescending(rule => owners.TryGetValue(task.Key, out long ownerId) && rule.ProjectId == ownerId).ThenBy(rule => rule.ProjectId).ThenBy(rule => rule.PersonId).ThenBy(rule => rule.Position)
                .ToArray();
            RuleDateRun[] dateRuns = task.Select(start => start.DateRun).OfType<RuleDateRun>().ToArray();
            RuleProgress progress = new() { Id = Guid.NewGuid() };
            db.RuleProgress.Add(progress);
            queued.Add(new RunRules(task.Key, rules.Select(rule => rule.Id).ToArray(), cause with { Id = cause.Id ?? db.ChangeId() ?? progress.Id }, progress.Id)
            {
                Triggers = rules.Select(rule => rule.Trigger).ToArray(),
                DateRuns = dateRuns,
                Subjects = task.SelectMany(start => start.Subjects ?? []).ToArray(),
            });
        }

        await jobs.EnqueueAllAsync(queued, cancellationToken);
    }
}
