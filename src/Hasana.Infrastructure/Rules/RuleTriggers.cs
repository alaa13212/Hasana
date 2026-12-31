using Microsoft.EntityFrameworkCore.ChangeTracking;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleTriggers(HasanaDbContext db, IRuleQueue queue, IRuleIntakeCauses intakeCauses, IOwedAnswers owedAnswers, IChangeActor actor) : IRuleTriggers
{
    /// <summary>What the saves begun and not yet queued for did: one save, and those another interceptor makes once it is written.</summary>
    private List<NotedHappening> _noted = new();

    private bool _isStartingNone;

    /// <summary>The tasks that landed in an Intake in the last change that had any do so.</summary>
    private (Guid? ChangeId, HashSet<long> TaskIds) _landed = (null, []);

    /// <summary>The Rules that run and the change being saved may start: every one, or for a change a Rule made those that others may set off and that did not lead to it.</summary>
    private IQueryable<Rule> Startable
    {
        get
        {
            IQueryable<Rule> running = db.Rules.Running().AsNoTracking();
            if (actor.Rule is null)
                return running;

            long[] led = CauseOf(actor).Led;
            return running.Where(rule => rule.CanBeSetOffByRules && !led.Contains(rule.Id));
        }
    }

    public void Note()
    {
        foreach (EntityEntry<UndoableChangeBase> change in db.ChangeTracker.TrackedEntries<UndoableChangeBase>().Where(entry => entry.State == EntityState.Added))
            change.Entity.CauseId = db.ChangeId();

        if (!_isStartingNone)
            _noted.AddRange(SavedHappenings.Read(db.ChangeTracker));
    }

    public void NoteAsked(IReadOnlyCollection<NewlyAsked> asked)
    {
        if (!_isStartingNone)
            _noted.AddRange(asked.Select(item => new NotedHappening(() => item.TaskId, new TaskHappening(RuleTriggerKind.NewlyMine) { PersonId = item.PersonId, Change = RuleTriggerChoice.Asked })));
    }

    public void NoteDelivered(long taskId)
    {
        if (!_isStartingNone)
            _noted.Add(new NotedHappening(() => taskId, new TaskHappening(RuleTriggerKind.ExpectedDelivered)));
    }

    public async Task QueueAsync(CancellationToken cancellationToken)
    {
        if (_noted.Count == 0)
            return;

        List<TaskEvent> events = _noted.Select(noted => new TaskEvent(noted.TaskId(), noted.Happening)).ToList();
        _noted = new List<NotedHappening>();
        NoteLandings(events);
        IntakePlace[] landings = events.Where(item => item.Happening is { Kind: RuleTriggerKind.LandedInIntake, TeamId: not null }).Select(item => new IntakePlace(item.TaskId, item.Happening.TeamId!.Value)).Distinct().ToArray();
        await intakeCauses.KeepAsync(landings, actor.Rule is null ? [] : CauseOf(actor).Led, cancellationToken);
        RuleTriggerKind[] kinds = events.Select(item => item.Happening.Kind).Distinct().ToArray();
        if (!await Startable.AnyAsync(rule => kinds.Contains(rule.TriggerKind), cancellationToken))
            return;

        long[] taskIds = events.Select(item => item.TaskId).Distinct().ToArray();
        IQueryable<TaskListing> listings = db.TaskListings();
        List<Rule> rules = await Startable
            .Where(rule => kinds.Contains(rule.TriggerKind) && listings.Any(listing => taskIds.Contains(listing.TaskId) && listing.ProjectId == rule.ProjectId))
            .ToListAsync(cancellationToken);
        List<RuleStart> starts = [.. await ReadIntakeStartsAsync(events, cancellationToken), .. await ReadPersonStartsAsync(events, cancellationToken)];
        if (rules.Count == 0)
        {
            await queue.AddAsync(starts, CauseOf(actor), cancellationToken);
            return;
        }

        if (rules.Exists(rule => rule is { TriggerKind: RuleTriggerKind.AddedToProject, CanRunOnSubtasks: true }))
            events.AddRange(await ReadAddedBelowAsync(events, cancellationToken));

        starts.AddRange(await ReadStartsAsync(rules, events.ToLookup(item => item.TaskId, item => item.Happening), cancellationToken));
        await queue.AddAsync(starts, CauseOf(actor), cancellationToken);
    }

    public void Forget() => _noted = new List<NotedHappening>();

    public void StartNone() => _isStartingNone = true;

    /// <summary>What the changes of <paramref name="actor" /> set Rules off with.</summary>
    private static RuleCause CauseOf(IChangeActor actor) => actor.Rule is { } mark ? mark.Cause.Through(mark.RuleId) : RuleCause.Of(actor.Maker);

    private void NoteLandings(List<TaskEvent> events)
    {
        List<TaskEvent> landings = events.Where(item => item.Happening.Kind == RuleTriggerKind.LandedInIntake).ToList();
        if (landings.Count > 0)
            _landed = (db.ChangeId(), landings.Select(item => item.TaskId).Concat(IsInLandingChange() ? _landed.TaskIds : []).ToHashSet());
    }

    /// <summary>
    ///     The Rules of the Intakes that the tasks of <paramref name="events" /> wait in now that the events start, each with its task. In the change that brings a task there, only its landing counts.
    /// </summary>
    private async Task<List<RuleStart>> ReadIntakeStartsAsync(List<TaskEvent> events, CancellationToken cancellationToken)
    {
        ILookup<long, TaskHappening> happenings = events
            .Where(item => item.Happening.Kind == RuleTriggerKind.LandedInIntake || !IsInLandingChange() || !_landed.TaskIds.Contains(item.TaskId))
            .ToLookup(item => item.TaskId, item => item.Happening);
        long[] taskIds = happenings.Select(task => task.Key).ToArray();
        RuleTriggerKind[] kinds = happenings.SelectMany(task => task).Select(happening => happening.Kind).Distinct().ToArray();
        IQueryable<TaskItem> waiting = db.Tasks.Where(TaskItem.IS_IN_INTAKE).Where(task => taskIds.Contains(task.Id));
        List<Rule> rules = await Startable.Where(rule => rule.TeamId != null && kinds.Contains(rule.TriggerKind) && waiting.Any(task => task.AssigneeTeamId == rule.TeamId)).ToListAsync(cancellationToken);
        if (rules.Count == 0)
            return [];

        ILookup<IntakePlace, long> causes = await intakeCauses.ReadAsync(rules.Exists(rule => rule.TriggerKind == RuleTriggerKind.TriageTargetPassed) ? taskIds : [], cancellationToken);
        var places = await waiting.Select(task => new { task.Id, TeamId = task.AssigneeTeamId, IsSubtask = task.ParentId != null }).ToListAsync(cancellationToken);
        return places
            .SelectMany(place => rules
                .Where(rule => rule.TeamId == place.TeamId && (rule.CanRunOnSubtasks || !place.IsSubtask) && happenings[place.Id].Any(happening => IsStartedInIntakeBy(rule, happening)))
                .Where(rule => rule.TriggerKind != RuleTriggerKind.TriageTargetPassed || MayFollow(rule, causes[new IntakePlace(place.Id, rule.TeamId!.Value)].ToList()))
                .Select(rule => new RuleStart(place.Id, rule)))
            .ToList();
    }

    /// <summary>The Rules of the people on whose My Tasks the tasks of <paramref name="events" /> are now that the events start, each with its task.</summary>
    private async Task<List<RuleStart>> ReadPersonStartsAsync(List<TaskEvent> events, CancellationToken cancellationToken)
    {
        RuleTriggerKind[] kinds = events.Select(item => item.Happening.Kind).Distinct().ToArray();
        IQueryable<Rule> meant = Startable.Where(rule => rule.PersonId != null && kinds.Contains(rule.TriggerKind));
        if (!await meant.AnyAsync(cancellationToken))
            return [];

        ILookup<long, TaskHappening> happenings = events.ToLookup(item => item.TaskId, item => item.Happening);
        long[] taskIds = happenings.Select(task => task.Key).ToArray();
        WaitingAnswers owed = await owedAnswers.ReadOwedAsync(taskIds, cancellationToken);
        var tasks = await db.Tasks.Where(task => taskIds.Contains(task.Id)).Select(task => new { task.Id, task.AssigneeId, IsSubtask = task.ParentId != null }).ToListAsync(cancellationToken);
        ILookup<long, long> keepers = tasks.SelectMany(task => owed.OwersOn(task.Id).Append(task.AssigneeId ?? 0).Distinct(), (task, personId) => (task.Id, PersonId: personId))
            .ToLookup(kept => kept.Id, kept => kept.PersonId);
        long[] personIds = keepers.SelectMany(kept => kept).Distinct().ToArray();
        ILookup<long, Rule> rules = (await meant.Where(rule => personIds.Contains(rule.PersonId!.Value)).ToListAsync(cancellationToken)).ToLookup(rule => rule.PersonId!.Value);
        return tasks
            .SelectMany(task => keepers[task.Id].SelectMany(personId => rules[personId])
                .Where(rule => (rule.CanRunOnSubtasks || !task.IsSubtask) && happenings[task.Id].Any(happening => IsStartedOnMyTasksBy(rule, happening)))
                .Select(rule => new RuleStart(task.Id, rule) { Subjects = SubjectsOf(rule, happenings[task.Id]) }))
            .ToList();
    }

    /// <summary>Whether the open change is the one that brought the tasks of <see cref="_landed" /> to their Intake.</summary>
    private bool IsInLandingChange() => db.ChangeId() == _landed.ChangeId;

    /// <summary>Those of <paramref name="rules" /> that <paramref name="happenings" /> start, each with its task.</summary>
    private async Task<List<RuleStart>> ReadStartsAsync(List<Rule> rules, ILookup<long, TaskHappening> happenings, CancellationToken cancellationToken)
    {
        long[] taskIds = happenings.Select(task => task.Key).ToArray();
        ILookup<long, Rule> byProject = rules.ToLookup(rule => rule.ProjectId!.Value);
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

    /// <summary>Whether <paramref name="rule" /> may start for what the Rules with <paramref name="causeIds" /> led to: always when there are none.</summary>
    private static bool MayFollow(Rule rule, IReadOnlyCollection<long> causeIds) => causeIds.Count == 0 || rule.CanBeSetOffByRules && !causeIds.Contains(rule.Id);

    private static bool IsStartedBy(Rule rule, TaskHappening happening) => (happening.ProjectId is null || happening.ProjectId == rule.ProjectId) && rule.Trigger.IsMetBy(happening);

    private static bool IsStartedInIntakeBy(Rule rule, TaskHappening happening) =>
        (happening.Kind != RuleTriggerKind.LandedInIntake || happening.TeamId == rule.TeamId) && rule.Trigger.IsMetBy(happening);

    private static bool IsStartedOnMyTasksBy(Rule rule, TaskHappening happening) =>
        (happening.Kind is not (RuleTriggerKind.NewlyMine or RuleTriggerKind.BackToMe) || happening.PersonId == rule.PersonId) && rule.Trigger.IsMetBy(happening);

    /// <summary>The Custom fields and Tags that those of <paramref name="happenings" /> that start <paramref name="rule" />, one of a person, changed.</summary>
    private static IReadOnlyList<RuleSubject> SubjectsOf(Rule rule, IEnumerable<TaskHappening> happenings) => happenings.Where(happening => IsStartedOnMyTasksBy(rule, happening))
        .Select(happening => happening switch
        {
            { FieldId: { } fieldId } => new RuleSubject(rule.Id, RuleThing.Field, fieldId),
            { TagId: { } tagId } => new RuleSubject(rule.Id, RuleThing.Tag, tagId),
            _ => (RuleSubject?)null,
        })
        .OfType<RuleSubject>().Distinct().ToList();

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
