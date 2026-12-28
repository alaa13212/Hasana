using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Projects;

internal sealed class MilestoneNews(HasanaDbContext db, IProjectActivityLog activity, INoticeProducer notices, IChangeActor actor, TimeProvider clock) : IMilestoneNews
{
    public async Task NoteAsync(CancellationToken cancellationToken)
    {
        if (!db.ChangeTracker.TrackedEntries<TaskItem>().Any(entry => entry.Entity.IsMilestone && entry.State != EntityState.Deleted))
            return;

        db.ChangeTracker.DetectChanges();
        List<EntityEntry<TaskItem>> milestones = db.ChangeTracker.TrackedEntries<TaskItem>().Where(entry => entry.Entity.IsMilestone && entry.State != EntityState.Deleted).ToList();
        if (milestones.Count == 0)
            return;

        long[] undone = db.ChangeTracker.TrackedEntries<StatusChange>().Where(entry => entry.State == EntityState.Deleted).Select(entry => entry.Entity.TaskId).ToArray();
        foreach (EntityEntry<TaskItem> entry in milestones.Where(entry => IsReached(entry) && !undone.Contains(entry.Entity.Id)))
            activity.Record(entry.Entity.ProjectId, ProjectActivityChange.OfMilestone(ProjectActivityKind.MilestoneReached, entry.Entity));

        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
            return;

        List<EntityEntry<TaskItem>> late = milestones.Where(entry => entry.Entity.HasMilestoneLateNewsOn(calendar.Today)).ToList();
        if (late.Count == 0)
            return;

        ILookup<long, LateNewsChangeBase> holding = (await ReadHoldingAsync(late.Select(entry => entry.Entity.Id).ToArray(), cancellationToken)).ToLookup(change => change.TaskId);
        foreach (EntityEntry<TaskItem> entry in late)
        {
            TaskItem milestone = entry.Entity;
            if (holding[milestone.Id].FirstOrDefault(change => db.Entry(change).State == EntityState.Added) is { } made)
                made.HeldMilestoneLateFor = milestone.DueDate;
            else if (holding[milestone.Id].All(change => change.HeldMilestoneLateFor != milestone.DueDate))
                await TellLateAsync(milestone, IsChangedPast(entry) ? actor.Maker : Maker.HASANA, cancellationToken);
        }
    }

    public async Task TellHeldAsync(LateNewsChangeBase change, CancellationToken cancellationToken)
    {
        if (change.HeldMilestoneLateFor is not { } late || await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
            return;

        TaskItem? milestone = await db.Tasks.SingleOrDefaultAsync(task => task.Id == change.TaskId, cancellationToken);
        if (milestone is null || milestone.DueDate != late || !milestone.HasMilestoneLateNewsOn(calendar.Today))
            return;

        IReadOnlyList<LateNewsChangeBase> holding = await ReadHoldingAsync([milestone.Id], cancellationToken);
        if (holding.All(other => other == change || other.HeldMilestoneLateFor != late))
            await TellLateAsync(milestone, new Maker(ActorKind.Person, change.ActorId), cancellationToken);
    }

    private static bool IsReached(EntityEntry<TaskItem> entry) =>
        entry.Entity.IsReachedMilestone && (entry.State == EntityState.Added || entry.Property(task => task.ClosedAt).OriginalValue is null);

    /// <summary>Whether the open change set the Milestone's date, marked it or reopened it, rather than time passing.</summary>
    private static bool IsChangedPast(EntityEntry<TaskItem> entry) =>
        entry.State == EntityState.Added || entry.Property(task => task.DueDate).IsModified || entry.Property(task => task.IsMilestone).IsModified || entry.Property(task => task.ClosedAt).IsModified;

    /// <summary>The changes of the tasks with <paramref name="taskIds" /> that hold their notices, those the open change makes included and those it undoes left out.</summary>
    private async Task<IReadOnlyList<LateNewsChangeBase>> ReadHoldingAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        await db.DateChanges.Where(change => taskIds.Contains(change.TaskId) && change.IsNoticeHeld && change.HeldMilestoneLateFor != null).LoadAsync(cancellationToken);
        await db.StatusChanges.Where(change => taskIds.Contains(change.TaskId) && change.IsNoticeHeld && change.HeldMilestoneLateFor != null).LoadAsync(cancellationToken);
        return db.ChangeTracker.TrackedEntries<LateNewsChangeBase>()
            .Where(entry => entry.State != EntityState.Deleted && entry.Entity.IsNoticeHeld && taskIds.Contains(entry.Entity.TaskId))
            .Select(entry => entry.Entity).ToList();
    }

    private async Task TellLateAsync(TaskItem milestone, Maker maker, CancellationToken cancellationToken)
    {
        milestone.MilestoneLateToldFor = milestone.DueDate;
        await db.Entry(milestone).Reference(task => task.Project).LoadAsync(cancellationToken);
        await notices.ProduceMilestoneLateAsync(milestone, maker, cancellationToken);
    }
}
