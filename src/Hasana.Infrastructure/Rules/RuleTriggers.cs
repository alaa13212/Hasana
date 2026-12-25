using Microsoft.EntityFrameworkCore.ChangeTracking;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleTriggers(HasanaDbContext db, IRuleQueue queue, IChangeActor actor) : IRuleTriggers
{
    /// <summary>What the saves begun and not yet queued for did: one save, and those another interceptor makes once it is written.</summary>
    private List<NotedHappening> _noted = new();

    private bool _isStartingNone;

    /// <summary>The Rules that run and the change being saved may start: every one, or for a change a Rule made those that others may set off and that did not lead to it.</summary>
    private IQueryable<Rule> Startable
    {
        get
        {
            IQueryable<Rule> running = db.Rules.Running().AsNoTracking();
            if (actor.Rule is null)
                return running;

            long[] chain = CauseOf(actor).Chain;
            return running.Where(rule => rule.CanBeSetOffByRules && !chain.Contains(rule.Id));
        }
    }

    public void Note()
    {
        foreach (EntityEntry<UndoableChangeBase> change in db.ChangeTracker.Entries<UndoableChangeBase>().Where(entry => entry.State == EntityState.Added))
            change.Entity.CauseId = db.ChangeId();

        if (!_isStartingNone)
            _noted.AddRange(SavedHappenings.Read(db.ChangeTracker));
    }

    public async Task QueueAsync(CancellationToken cancellationToken)
    {
        if (_noted.Count == 0)
            return;

        List<TaskEvent> events = _noted.Select(noted => new TaskEvent(noted.TaskId(), noted.Happening)).ToList();
        _noted = new List<NotedHappening>();
        long[] taskIds = events.Select(item => item.TaskId).Distinct().ToArray();
        RuleTriggerKind[] kinds = events.Select(item => item.Happening.Kind).Distinct().ToArray();
        IQueryable<TaskListing> listings = db.TaskListings();
        List<Rule> rules = await Startable
            .Where(rule => kinds.Contains(rule.TriggerKind) && listings.Any(listing => taskIds.Contains(listing.TaskId) && listing.ProjectId == rule.ProjectId))
            .ToListAsync(cancellationToken);
        if (rules.Count == 0)
            return;

        if (rules.Exists(rule => rule is { TriggerKind: RuleTriggerKind.AddedToProject, CanRunOnSubtasks: true }))
            events.AddRange(await ReadAddedBelowAsync(events, cancellationToken));

        await queue.AddAsync(await ReadStartsAsync(rules, events.ToLookup(item => item.TaskId, item => item.Happening), cancellationToken), CauseOf(actor), cancellationToken);
    }

    public void Forget() => _noted = new List<NotedHappening>();

    public void StartNone() => _isStartingNone = true;

    /// <summary>What the changes of <paramref name="actor" /> set Rules off with.</summary>
    private static RuleCause CauseOf(IChangeActor actor) => actor.Rule is { } mark ? mark.Cause.Through(mark.RuleId) : RuleCause.Of(actor.Maker);

    /// <summary>Those of <paramref name="rules" /> that <paramref name="happenings" /> start, each with its task.</summary>
    private async Task<List<RuleStart>> ReadStartsAsync(List<Rule> rules, ILookup<long, TaskHappening> happenings, CancellationToken cancellationToken)
    {
        long[] taskIds = happenings.Select(task => task.Key).ToArray();
        ILookup<long, Rule> byProject = rules.ToLookup(rule => rule.ProjectId);
        long[] projectIds = byProject.Select(project => project.Key).ToArray();
        List<RuleListing> places = await db.RuleListings().Where(listing => taskIds.Contains(listing.TaskId) && projectIds.Contains(listing.ProjectId)).Distinct().ToListAsync(cancellationToken);
        return places
            .SelectMany(place => byProject[place.ProjectId]
                .Where(rule => rule.CanRunOnSubtasks == place.CanRunOnSubtasks && happenings[place.TaskId].Any(happening => IsStartedBy(rule, happening)))
                .Select(rule => new RuleStart(place.TaskId, rule)))
            .ToList();
    }

    /// <summary>That the subtasks of each task <paramref name="events" /> added to a project came to it too, those left out that it listed already.</summary>
    private async Task<List<TaskEvent>> ReadAddedBelowAsync(List<TaskEvent> events, CancellationToken cancellationToken)
    {
        HashSet<HomeKey> added = events.Where(item => item.Happening is { Kind: RuleTriggerKind.AddedToProject, ProjectId: not null })
            .Select(item => new HomeKey(item.TaskId, item.Happening.ProjectId!.Value)).ToHashSet();
        long[] addedIds = added.Select(place => place.TaskId).Distinct().ToArray();
        long[] projectIds = added.Select(place => place.ProjectId).Distinct().ToArray();
        IQueryable<long> belowIds = db.TaskAncestors.Where(above => addedIds.Contains(above.AncestorId)).Select(above => above.TaskId);
        IQueryable<TaskHome> homes = db.TaskHomes.Where(home => projectIds.Contains(home.ProjectId));
        List<HomeInReach> reached = await homes.Where(home => belowIds.Contains(home.TaskId)).Select(home => new HomeInReach { TaskId = home.TaskId, HomeTaskId = home.TaskId, ProjectId = home.ProjectId })
            .Concat(homes.SelectMany(home => db.TaskAncestors.Where(above => above.AncestorId == home.TaskId && belowIds.Contains(above.TaskId)),
                (home, above) => new HomeInReach { TaskId = above.TaskId, HomeTaskId = home.TaskId, ProjectId = home.ProjectId }))
            .ToListAsync(cancellationToken);
        return reached.GroupBy(home => new HomeKey(home.TaskId, home.ProjectId))
            .Where(place => !added.Contains(place.Key) && place.All(home => added.Contains(new HomeKey(home.HomeTaskId, home.ProjectId))))
            .Select(place => new TaskEvent(place.Key.TaskId, new TaskHappening(RuleTriggerKind.AddedToProject, place.Key.ProjectId)))
            .ToList();
    }

    private static bool IsStartedBy(Rule rule, TaskHappening happening) => (happening.ProjectId is null || happening.ProjectId == rule.ProjectId) && rule.Trigger.IsMetBy(happening);

    /// <summary>A project a task is in by its own home or by the home of a task above it.</summary>
    private sealed class HomeInReach
    {
        public long TaskId { get; init; }

        /// <summary>The id of the task the project lists itself.</summary>
        public long HomeTaskId { get; init; }

        public long ProjectId { get; init; }
    }

    /// <summary>Something that happened to a task.</summary>
    private readonly record struct TaskEvent(long TaskId, TaskHappening Happening);
}
