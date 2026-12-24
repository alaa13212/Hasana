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
        List<ListedRule> listed = await (from home in db.TaskHomes
                join rule in db.Rules.Running() on home.ProjectId equals rule.ProjectId
                where taskIds.Contains(home.TaskId)
                select new ListedRule(home.TaskId, home.Task.ProjectId == home.ProjectId, rule))
            .AsNoTracking().ToListAsync(cancellationToken);
        foreach (IGrouping<long, ListedRule> onTask in listed.GroupBy(item => item.TaskId).OrderBy(task => task.Key))
        {
            long[] started = onTask.Where(item => happenings[onTask.Key].Any(item.IsStartedBy))
                .OrderByDescending(item => item.IsOwning).ThenBy(item => item.Rule.ProjectId).ThenBy(item => item.Rule.Position)
                .Select(item => item.Rule.Id).ToArray();
            if (started.Length > 0)
                await jobs.EnqueueAsync(new RunRules(onTask.Key, started, actor.Maker), cancellationToken);
        }
    }

    public void Forget() => _noted = new List<Noted>();

    public void StartNone() => _isStartingNone = true;

    private void NoteHome(EntityEntry<TaskHome> home)
    {
        TaskHome place = home.Entity;
        if (home.State == EntityState.Added)
            _noted.Add(new Noted(() => place.TaskId, new TaskHappening(RuleTriggerKind.AddedToProject, place.ProjectId)));

        bool isMoved = home.State == EntityState.Added || home.State == EntityState.Modified && home.Property(item => item.SectionId).IsModified;
        if (isMoved && place.SectionId is { } sectionId)
            _noted.Add(new Noted(() => place.TaskId, new TaskHappening(RuleTriggerKind.MovedToSection, place.ProjectId, sectionId)));
    }

    /// <summary>A Rule of a project that lists the task.</summary>
    private sealed record ListedRule(long TaskId, bool IsOwning, Rule Rule)
    {
        public bool IsStartedBy(TaskHappening happening) =>
            (happening.ProjectId is null || happening.ProjectId == Rule.ProjectId) && Rule.Trigger.IsMetBy(happening);
    }

    /// <summary>Something that happened to a task, whose id is known once it is saved.</summary>
    private readonly record struct Noted(Func<long> TaskId, TaskHappening Happening);
}
