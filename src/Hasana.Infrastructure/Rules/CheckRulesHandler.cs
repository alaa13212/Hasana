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

/// <summary>Keeps how far each Rule works, holding its project, and tells its team once when that is less than before. Of a Rule that does not run it keeps only that it works better.</summary>
internal sealed class CheckRulesHandler(HasanaDbContext db, IWorkChanges changes, IRuleFaults faults, INoticeProducer notices, ILiveReach reach) : IJobHandler<CheckRules>
{
    public async Task HandleAsync(CheckRules job, CancellationToken cancellationToken)
    {
        List<Rule> named = await db.Rules.Standing().AsNoTracking().Where(rule => job.RuleIds.Contains(rule.Id)).OrderBy(rule => rule.ProjectId).ThenBy(rule => rule.Position).ToListAsync(cancellationToken);
        foreach (Rule rule in named)
            await changes.ChangeOnProjectAsync(rule.ProjectId, () => CheckAsync(rule.Id, cancellationToken), cancellationToken);
    }

    private async Task CheckAsync(long ruleId, CancellationToken cancellationToken)
    {
        Rule? rule = await db.Rules.Standing().Include(item => item.Project).Include(item => item.Actions).Include(item => item.Seats).SingleOrDefaultAsync(item => item.Id == ruleId, cancellationToken);
        if (rule is null)
            return;

        RuleHealth found = RuleFault.HealthOf((await faults.ReadAsync([rule], reader: null, cancellationToken))[rule]);
        if (found == rule.Health || found > rule.Health && !rule.IsRunning)
            return;

        if (rule.Find(found))
            await notices.ProduceRuleBrokenAsync(rule, cancellationToken);

        reach.Record(db, [new LiveItem(LiveItemKind.Project, rule.ProjectId)]);
    }
}
