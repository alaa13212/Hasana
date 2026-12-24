using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleTriggers(HasanaDbContext db, IRuleRuns runs, IChangeActor actor) : IRuleTriggers
{
    /// <summary>What the saves begun and not yet queued for did: one save, and those another interceptor makes once it is written.</summary>
    private List<NotedHappening> _noted = new();

    private bool _isStartingNone;

    public void Note()
    {
        if (!_isStartingNone && actor.Kind != ActorKind.Rule)
            _noted.AddRange(SavedHappenings.Read(db.ChangeTracker));
    }

    public async Task QueueAsync(CancellationToken cancellationToken)
    {
        if (_noted.Count == 0)
            return;

        ILookup<long, TaskHappening> happenings = _noted.ToLookup(noted => noted.TaskId(), noted => noted.Happening);
        _noted = new List<NotedHappening>();
        long[] taskIds = happenings.Select(task => task.Key).ToArray();
        RuleTriggerKind[] kinds = happenings.SelectMany(task => task).Select(happening => happening.Kind).Distinct().ToArray();
        ILookup<long, Rule> rules = (await db.Rules.Running().AsNoTracking()
                .Where(rule => kinds.Contains(rule.TriggerKind) && db.TaskHomes.Any(home => taskIds.Contains(home.TaskId) && home.ProjectId == rule.ProjectId))
                .ToListAsync(cancellationToken))
            .ToLookup(rule => rule.ProjectId);
        if (rules.Count == 0)
            return;

        long[] projectIds = rules.Select(project => project.Key).ToArray();
        List<HomeKey> homes = await db.TaskHomes.Where(home => taskIds.Contains(home.TaskId) && projectIds.Contains(home.ProjectId))
            .Select(home => new HomeKey(home.TaskId, home.ProjectId)).ToListAsync(cancellationToken);
        List<RuleStart> starts = homes
            .SelectMany(home => rules[home.ProjectId].Where(rule => happenings[home.TaskId].Any(happening => IsStartedBy(rule, happening))).Select(rule => new RuleStart(home.TaskId, rule)))
            .ToList();
        await runs.QueueAsync(starts, actor.Maker, cancellationToken);
    }

    public void Forget() => _noted = new List<NotedHappening>();

    public void StartNone() => _isStartingNone = true;

    private static bool IsStartedBy(Rule rule, TaskHappening happening) => (happening.ProjectId is null || happening.ProjectId == rule.ProjectId) && rule.Trigger.IsMetBy(happening);
}
