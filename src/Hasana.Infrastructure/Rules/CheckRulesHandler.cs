using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

/// <summary>
///     Keeps what each Rule misses and how far it works, holding its project, and tells its team once when it works less than before. Of a Rule that does not run it keeps no worse than it worked
///     when it last ran. Whoever has the Rules open sees any change in what is missing.
/// </summary>
internal sealed class CheckRulesHandler(HasanaDbContext db, IWorkChanges changes, IRuleFaults faults, INoticeProducer notices, ILiveReach reach) : IJobHandler<CheckRules>
{
    public async Task HandleAsync(CheckRules job, CancellationToken cancellationToken)
    {
        long[] projectIds = await db.Rules.Standing().Where(rule => job.RuleIds.Contains(rule.Id)).Select(rule => rule.ProjectId).Distinct().Order().ToArrayAsync(cancellationToken);
        foreach (long projectId in projectIds)
            await changes.ChangeOnProjectAsync(projectId, () => CheckAsync(projectId, job.RuleIds, cancellationToken), cancellationToken);
    }

    /// <summary>Looks over those of the Rules with <paramref name="ruleIds" /> that are of the project with <paramref name="projectId" />.</summary>
    private async Task CheckAsync(long projectId, long[] ruleIds, CancellationToken cancellationToken)
    {
        List<Rule> rules = await db.Rules.Standing().Where(rule => rule.ProjectId == projectId && ruleIds.Contains(rule.Id)).OrderBy(rule => rule.Position).ThenBy(rule => rule.Id)
            .Include(rule => rule.Project).Include(rule => rule.Actions).Include(rule => rule.Seats).Include(rule => rule.Namings).AsSplitQuery().ToListAsync(cancellationToken);
        bool isChanged = false;
        foreach ((Rule rule, RuleFindings found) in await faults.FindAsync(rules, cancellationToken))
        {
            isChanged |= rule.KeepMissing(found);
            if (found.Health == rule.Health || found.Health > rule.Health && !rule.IsRunning)
                continue;

            isChanged = true;
            if (rule.Find(found.Health))
                await notices.ProduceRuleBrokenAsync(rule, cancellationToken);
        }

        if (isChanged)
            reach.Record(db, [new LiveItem(LiveItemKind.Project, projectId)]);
    }
}
