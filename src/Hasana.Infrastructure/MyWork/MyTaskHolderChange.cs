using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.MyWork;

/// <summary>What saves change of whose My Tasks show which tasks.</summary>
internal sealed class MyTaskHolderChange
{
    public HashSet<long> TaskIds { get; } = [];

    public HashSet<long> DeliverableIds { get; } = [];

    public HashSet<long> DecisionRequestIds { get; } = [];

    /// <summary>The people the saves take a task, a review or a decision from.</summary>
    public HashSet<long> PersonIds { get; } = [];

    /// <summary>Whether the saves change who is asked to act for a team.</summary>
    public bool HasRerouted { get; private set; }

    public bool IsEmpty => TaskIds.Count == 0 && DeliverableIds.Count == 0 && DecisionRequestIds.Count == 0 && !HasRerouted;

    /// <summary>Adds what the pending changes of <paramref name="tracker" /> are about to change.</summary>
    public void Add(ChangeTracker tracker)
    {
        foreach (EntityEntry entry in tracker.Entries().Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            Add(entry);
    }

    private void Add(EntityEntry entry)
    {
        switch (entry.Entity)
        {
            case TaskItem task when HasModified(entry, nameof(TaskItem.AssigneeId), nameof(TaskItem.ClosedAt)):
                TaskIds.Add(task.Id);
                AddPerson(entry, nameof(TaskItem.AssigneeId));
                break;
            case ReviewReviewer reviewer when entry.State != EntityState.Modified || HasModified(entry, nameof(ReviewReviewer.IsAwaited)):
                DeliverableIds.Add(reviewer.DeliverableId);
                PersonIds.Add(reviewer.PersonId);
                break;
            case Deliverable deliverable when HasModified(entry, nameof(Deliverable.IsAwaited), nameof(Deliverable.TeamId)):
                DeliverableIds.Add(deliverable.Id);
                break;
            case DecisionRound round when entry.State != EntityState.Modified
                                          || HasModified(entry, nameof(DecisionRound.DeciderId), nameof(DecisionRound.TeamId), nameof(DecisionRound.Outcome), nameof(DecisionRound.EndedAt)):
                DecisionRequestIds.Add(round.RequestId);
                AddPerson(entry, nameof(DecisionRound.DeciderId));
                break;
            case TeamMembership:
            case Team when HasModified(entry, nameof(Team.ParentId)):
            case Person when HasModified(entry, nameof(Person.DeactivatedAt)):
                HasRerouted = true;
                break;
        }
    }

    private void AddPerson(EntityEntry entry, string propertyName)
    {
        if (entry.State == EntityState.Modified && entry.Property(propertyName).OriginalValue is long personId)
            PersonIds.Add(personId);
    }

    private static bool HasModified(EntityEntry entry, params IEnumerable<string> propertyNames) =>
        entry.State == EntityState.Modified && propertyNames.Any(name => !Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue));
}
