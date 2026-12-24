using Hasana.Application.Jobs;
using Hasana.Application.Rules;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleTriggers(HasanaDbContext db, IJobQueue jobs, IChangeActor actor) : IRuleTriggers
{
    /// <summary>What the saves begun and not yet queued for did: one save, and those another interceptor makes once it is written.</summary>
    private List<Noted> _noted = new();

    private bool _isStartingNone;

    public void Note()
    {
        if (_isStartingNone || actor.Kind == ActorKind.Rule)
            return;

        foreach (EntityEntry<TaskHome> home in db.ChangeTracker.Entries<TaskHome>())
            NoteHome(home);

        long[] undone = db.ChangeTracker.Entries<StatusChange>().Where(entry => entry.State == EntityState.Deleted).Select(entry => entry.Entity.TaskId).ToArray();
        foreach (EntityEntry<TaskItem> task in db.ChangeTracker.Entries<TaskItem>())
        {
            if (task.State == EntityState.Modified && task.Property(item => item.Status).IsModified && !undone.Contains(task.Entity.Id))
                _noted.Add(new Noted(() => task.Entity.Id, new TaskHappening(RuleTriggerKind.StatusSet, Status: task.Entity.Status)));
        }
    }

    public async Task QueueAsync(CancellationToken cancellationToken)
    {
        if (_noted.Count == 0)
            return;

        ILookup<long, TaskHappening> happenings = _noted.ToLookup(noted => noted.TaskId(), noted => noted.Happening);
        _noted = new List<Noted>();
        long[] taskIds = happenings.Select(task => task.Key).ToArray();
        RuleTriggerKind[] kinds = happenings.SelectMany(task => task).Select(happening => happening.Kind).Distinct().ToArray();
        ILookup<long, Rule> rules = (await db.Rules.Running().AsNoTracking()
                .Where(rule => kinds.Contains(rule.TriggerKind) && db.TaskHomes.Any(home => taskIds.Contains(home.TaskId) && home.ProjectId == rule.ProjectId))
                .ToListAsync(cancellationToken))
            .ToLookup(rule => rule.ProjectId);
        if (rules.Count == 0)
            return;

        long[] projectIds = rules.Select(project => project.Key).ToArray();
        List<ListedIn> places = await db.TaskHomes.Where(home => taskIds.Contains(home.TaskId) && projectIds.Contains(home.ProjectId))
            .Select(home => new ListedIn(home.TaskId, home.ProjectId, home.Task.ProjectId == home.ProjectId)).ToListAsync(cancellationToken);
        foreach (IGrouping<long, ListedIn> listed in places.GroupBy(place => place.TaskId).OrderBy(task => task.Key))
        {
            long[] started = listed.OrderByDescending(place => place.IsOwning).ThenBy(place => place.ProjectId)
                .SelectMany(place => rules[place.ProjectId].Where(rule => happenings[listed.Key].Any(happening => IsStartedBy(rule, happening))).OrderBy(rule => rule.Position))
                .Select(rule => rule.Id).ToArray();
            if (started.Length > 0)
                await EnqueueAsync(listed.Key, started, cancellationToken);
        }
    }

    public void Forget() => _noted = new List<Noted>();

    public void StartNone() => _isStartingNone = true;

    private static bool IsStartedBy(Rule rule, TaskHappening happening) => (happening.ProjectId is null || happening.ProjectId == rule.ProjectId) && rule.Trigger.IsMetBy(happening);

    private Task EnqueueAsync(long taskId, long[] ruleIds, CancellationToken cancellationToken)
    {
        RuleProgress progress = new() { Id = Guid.NewGuid() };
        db.RuleProgress.Add(progress);
        return jobs.EnqueueAsync(new RunRules(taskId, ruleIds, actor.Maker, progress.Id), cancellationToken);
    }

    private void NoteHome(EntityEntry<TaskHome> home)
    {
        TaskHome place = home.Entity;
        if (home.State == EntityState.Added)
            _noted.Add(new Noted(() => place.TaskId, new TaskHappening(RuleTriggerKind.AddedToProject, place.ProjectId)));

        bool isMoved = home.State == EntityState.Added || home.State == EntityState.Modified && home.Property(item => item.SectionId).IsModified;
        if (isMoved && place.SectionId is { } sectionId)
            _noted.Add(new Noted(() => place.TaskId, new TaskHappening(RuleTriggerKind.MovedToSection, place.ProjectId, sectionId)));
    }

    /// <summary>A project that lists the task, and whether it owns it.</summary>
    private readonly record struct ListedIn(long TaskId, long ProjectId, bool IsOwning);

    /// <summary>Something that happened to a task, whose id is known once it is saved.</summary>
    private readonly record struct Noted(Func<long> TaskId, TaskHappening Happening);
}
