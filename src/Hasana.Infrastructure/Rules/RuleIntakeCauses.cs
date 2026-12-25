using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleIntakeCauses(HasanaDbContext db) : IRuleIntakeCauses
{
    public async Task KeepAsync(IReadOnlyCollection<IntakePlace> landings, long[] ruleIds, CancellationToken cancellationToken)
    {
        if (landings.Count == 0)
            return;

        long[] taskIds = landings.Select(landing => landing.TaskId).ToArray();
        List<RuleIntakeCause> before = (await db.RuleIntakeCauses.Where(cause => taskIds.Contains(cause.TaskId)).ToListAsync(cancellationToken))
            .FindAll(cause => landings.Contains(new IntakePlace(cause.TaskId, cause.TeamId)));
        List<long> keptIds = ruleIds.Length == 0 ? [] : await db.Rules.IgnoreQueryFilters().Where(rule => ruleIds.Contains(rule.Id)).Select(rule => rule.Id).ToListAsync(cancellationToken);
        List<RuleIntakeCause> gone = before.FindAll(cause => !keptIds.Contains(cause.RuleId));
        HashSet<(IntakePlace Landing, long RuleId)> known = before.Select(cause => (new IntakePlace(cause.TaskId, cause.TeamId), cause.RuleId)).ToHashSet();
        List<RuleIntakeCause> added = landings.SelectMany(landing => keptIds.Where(ruleId => !known.Contains((landing, ruleId))),
            (landing, ruleId) => new RuleIntakeCause { TaskId = landing.TaskId, TeamId = landing.TeamId, RuleId = ruleId }).ToList();
        if (gone.Count == 0 && added.Count == 0)
            return;

        db.RuleIntakeCauses.RemoveRange(gone);
        db.RuleIntakeCauses.AddRange(added);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<ILookup<IntakePlace, long>> ReadAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        List<RuleIntakeCause> causes = taskIds.Length == 0 ? [] : await db.RuleIntakeCauses.AsNoTracking().Where(cause => taskIds.Contains(cause.TaskId)).ToListAsync(cancellationToken);
        return causes.ToLookup(cause => new IntakePlace(cause.TaskId, cause.TeamId), cause => cause.RuleId);
    }
}
