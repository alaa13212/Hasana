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
///     Keeps what each Rule misses and how far it works, holding its project, team or person, and tells its team or person once when it works less than before. Of a Rule that does not run it keeps no worse than it worked
///     when it last ran. Whoever has the Rules open sees any change in what is missing.
/// </summary>
internal sealed class CheckRulesHandler(HasanaDbContext db, IWorkChanges changes, IRuleFaults faults, INoticeProducer notices, ILiveReach reach) : IJobHandler<CheckRules>
{
    public async Task HandleAsync(CheckRules job, CancellationToken cancellationToken)
    {
        List<RuleHolder> holders = await db.Rules.Standing().Where(rule => job.RuleIds.Contains(rule.Id)).Select(rule => new { rule.ProjectId, rule.TeamId, rule.PersonId }).Distinct()
            .OrderBy(holder => holder.ProjectId).ThenBy(holder => holder.TeamId).ThenBy(holder => holder.PersonId).Select(holder => new RuleHolder(holder.ProjectId, holder.TeamId, holder.PersonId)).ToListAsync(cancellationToken);
        foreach (RuleHolder holder in holders)
            await new RuleHold(holder).ChangeAsync(changes, () => CheckAsync(holder, job.RuleIds, cancellationToken), cancellationToken);
    }

    /// <summary>Looks over those of the Rules with <paramref name="ruleIds" /> that are of <paramref name="holder" />.</summary>
    private async Task CheckAsync(RuleHolder holder, long[] ruleIds, CancellationToken cancellationToken)
    {
        List<Rule> rules = await db.Rules.Of(holder).Where(rule => ruleIds.Contains(rule.Id)).OrderBy(rule => rule.Position).ThenBy(rule => rule.Id)
            .Include(rule => rule.Project).Include(rule => rule.Person).Include(rule => rule.Actions).Include(rule => rule.Seats).Include(rule => rule.Namings).AsSplitQuery().ToListAsync(cancellationToken);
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
            reach.Record(db, [holder.ProjectId is { } projectId ? new LiveItem(LiveItemKind.Project, projectId) : LiveItem.RulesOf(holder)]);
    }
}
