using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.MyWork;

/// <summary>What saves change of whose My Tasks show which tasks.</summary>
internal sealed class MyTaskHolderChange
{
    public HashSet<long> TaskIds { get; } = [];

    /// <summary>The deliverables the saves change, each with its task once <see cref="IMyTaskLeavings.PrepareAsync" /> has read it.</summary>
    public Dictionary<long, long?> TaskOfDeliverable { get; } = [];

    /// <summary>The Decision requests the saves change, each with its task once <see cref="IMyTaskLeavings.PrepareAsync" /> has read it.</summary>
    public Dictionary<long, long?> TaskOfDecisionRequest { get; } = [];

    /// <summary>The people the saves take a task, a review or a decision from, or ask or stop asking to answer a Wizard round.</summary>
    public HashSet<long> PersonIds { get; } = [];

    /// <summary>The people and teams the saves ask for an answer asked of others before.</summary>
    public HashSet<AskedAnew> Asked { get; } = [];

    /// <summary>The teams the saves give another Dispatcher.</summary>
    public HashSet<long> RedispatchedTeamIds { get; } = [];

    /// <summary>The teams the saves give another lead or move in the tree.</summary>
    public HashSet<long> ReledTeamIds { get; } = [];

    /// <summary>The people the saves deactivate or activate again.</summary>
    public HashSet<long> SwitchedPersonIds { get; } = [];

    /// <summary>The people asked to act before the saves for each team they may change that of.</summary>
    public Dictionary<long, long[]> RoutersBefore { get; } = [];

    /// <summary>The tokens that undo the changes the saves are part of, by the id of the task changed.</summary>
    public Dictionary<long, Guid> UndoTokens { get; } = [];

    public bool IsEmpty => TaskIds.Count == 0 && TaskOfDeliverable.Count == 0 && TaskOfDecisionRequest.Count == 0 && RoutersBefore.Count == 0;

    /// <summary>The ids of the tasks the saves change, with those of the deliverables and Decision requests they change.</summary>
    public long[] AllTaskIds => TaskIds.Concat(TaskOfDeliverable.Values.OfType<long>()).Concat(TaskOfDecisionRequest.Values.OfType<long>()).Distinct().ToArray();

    /// <summary>Adds what the pending changes of <paramref name="tracker" /> are about to change.</summary>
    public void Add(ChangeTracker tracker)
    {
        foreach (EntityEntry entry in tracker.Entries().Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            Add(entry);

        foreach (EntityEntry<UndoableChangeBase> entry in tracker.Entries<UndoableChangeBase>().Where(entry => entry.State != EntityState.Deleted))
            UndoTokens[entry.Entity.TaskId] = entry.Entity.Token;
    }

    /// <summary>The id of the task <paramref name="asked" /> is an answer on; null when it is unknown.</summary>
    public long? TaskOf(AskedAnew asked) => (asked.IsDecision ? TaskOfDecisionRequest : TaskOfDeliverable).GetValueOrDefault(asked.ItemId);

    private void Add(EntityEntry entry)
    {
        switch (entry.Entity)
        {
            case TaskItem task when HasModified(entry, nameof(TaskItem.AssigneeId), nameof(TaskItem.ClosedAt)):
                TaskIds.Add(task.Id);
                AddPerson(entry, nameof(TaskItem.AssigneeId));
                break;
            case ReviewReviewer reviewer when entry.State != EntityState.Modified || HasModified(entry, nameof(ReviewReviewer.IsAwaited)):
                AddReviewer(reviewer, entry.State);
                break;
            case Deliverable deliverable when entry.State == EntityState.Deleted || HasModified(entry, nameof(Deliverable.IsAwaited), nameof(Deliverable.TeamId)):
                TaskOfDeliverable.TryAdd(deliverable.Id, null);
                if (deliverable.TeamId is { } teamId && HasModified(entry, nameof(Deliverable.TeamId)))
                    Asked.Add(new AskedAnew(deliverable.Id, IsDecision: false) { TeamId = teamId });

                break;
            case DecisionRound round when entry.State != EntityState.Modified
                                          || HasModified(entry, nameof(DecisionRound.DeciderId), nameof(DecisionRound.TeamId), nameof(DecisionRound.Outcome), nameof(DecisionRound.EndedAt)):
                AddDecisionRound(round, entry);
                break;
            case WizardAsk ask when entry.State != EntityState.Modified || HasModified(entry, nameof(WizardAsk.AskedAt)):
                TaskIds.Add(ask.TaskId);
                PersonIds.Add(ask.PersonId);
                break;
            case TaskWizardRound round when HasModified(entry, nameof(TaskWizardRound.ClosedAt)):
                TaskIds.Add(round.TaskId);
                break;
            case Attachment file when file.Answers is not null || HasModified(entry, nameof(Attachment.DeletedAt)):
                AddTask(file.TaskId);
                break;
            case TeamMembership membership when entry.State != EntityState.Modified || HasModified(entry, nameof(TeamMembership.Role)):
                AddMembership(membership, entry);
                break;
            case Team team when HasModified(entry, nameof(Team.ParentId)):
                ReledTeamIds.Add(team.Id);
                break;
            case Person person when HasModified(entry, nameof(Person.DeactivatedAt)):
                SwitchedPersonIds.Add(person.Id);
                break;
        }
    }

    private void AddReviewer(ReviewReviewer reviewer, EntityState state)
    {
        PersonIds.Add(reviewer.PersonId);
        if (reviewer.DeliverableId == 0)
        {
            AddTask(reviewer.Deliverable is { Review: { } review } ? review.TaskId : null);
            return;
        }

        TaskOfDeliverable.TryAdd(reviewer.DeliverableId, null);
        if (state == EntityState.Added)
            Asked.Add(new AskedAnew(reviewer.DeliverableId, IsDecision: false) { PersonId = reviewer.PersonId });
    }

    private void AddDecisionRound(DecisionRound round, EntityEntry entry)
    {
        AddPerson(entry, nameof(DecisionRound.DeciderId));
        if (round.RequestId == 0)
        {
            AddTask(round.Request is { } request ? request.TaskId : null);
            return;
        }

        TaskOfDecisionRequest.TryAdd(round.RequestId, null);
        if (HasModified(entry, nameof(DecisionRound.DeciderId), nameof(DecisionRound.TeamId)))
            Asked.Add(new AskedAnew(round.RequestId, IsDecision: true) { PersonId = round.DeciderId, TeamId = round.TeamId });
    }

    private void AddMembership(TeamMembership membership, EntityEntry entry)
    {
        TeamRole[] roles = [membership.Role, (TeamRole)entry.Property(nameof(TeamMembership.Role)).OriginalValue!];
        if (membership.TeamId == 0 || !roles.Any(TeamRoutingExtensions.ADDRESSED_ROLES.Contains))
            return;

        (roles.Contains(TeamRole.Lead) ? ReledTeamIds : RedispatchedTeamIds).Add(membership.TeamId);
    }

    private void AddTask(long? taskId)
    {
        if (taskId is > 0)
            TaskIds.Add(taskId.Value);
    }

    private void AddPerson(EntityEntry entry, string propertyName)
    {
        if (entry.State == EntityState.Modified && entry.Property(propertyName).OriginalValue is long personId)
            PersonIds.Add(personId);
    }

    private static bool HasModified(EntityEntry entry, params IEnumerable<string> propertyNames) =>
        entry.State == EntityState.Modified && propertyNames.Any(name => !Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue));

    /// <summary>A deliverable or Decision request asked of another person or team.</summary>
    internal readonly record struct AskedAnew(long ItemId, bool IsDecision)
    {
        public long? PersonId { get; init; }

        public long? TeamId { get; init; }

        /// <summary>The ids of the people it is asked of, with <paramref name="routers" /> being those asked to act for each team.</summary>
        public IEnumerable<long> PeopleIn(IReadOnlyDictionary<long, long[]> routers) =>
            PersonId is { } personId ? [personId] : TeamId is { } teamId ? routers[teamId] : [];
    }
}
