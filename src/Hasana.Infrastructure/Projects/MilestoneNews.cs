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
        List<EntityEntry<TaskItem>> milestones = db.ChangeTracker.Entries<TaskItem>().Where(entry => entry.Entity.IsMilestone && entry.State != EntityState.Deleted).ToList();
        if (milestones.Count == 0)
            return;

        long[] undone = db.ChangeTracker.Entries<StatusChange>().Where(entry => entry.State == EntityState.Deleted).Select(entry => entry.Entity.TaskId).ToArray();
        foreach (EntityEntry<TaskItem> entry in milestones.Where(entry => IsReached(entry) && !undone.Contains(entry.Entity.Id)))
            RecordReached(entry.Entity);

        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
            return;

        foreach (EntityEntry<TaskItem> entry in milestones.Where(entry => entry.Entity.HasMilestoneLateNewsOn(calendar.Today)))
            await TellLateAsync(entry, cancellationToken);
    }

    private static bool IsReached(EntityEntry<TaskItem> entry) =>
        entry.Entity.IsReachedMilestone && (entry.State == EntityState.Added || entry.Property(task => task.ClosedAt).OriginalValue is null);

    /// <summary>Whether the open change set the Milestone's date, marked it or reopened it, rather than time passing.</summary>
    private static bool IsChangedPast(EntityEntry<TaskItem> entry) =>
        entry.State == EntityState.Added || entry.Property(task => task.DueDate).IsModified || entry.Property(task => task.IsMilestone).IsModified || entry.Property(task => task.ClosedAt).IsModified;

    private void RecordReached(TaskItem milestone)
    {
        if (actor.Kind == ActorKind.Hasana && milestone.AssigneeId is null)
            return;

        activity.Record(milestone.ProjectId, ProjectActivityChange.OfMilestone(ProjectActivityKind.MilestoneReached, milestone) with { FallbackActorId = milestone.AssigneeId });
    }

    private async Task TellLateAsync(EntityEntry<TaskItem> entry, CancellationToken cancellationToken)
    {
        TaskItem milestone = entry.Entity;
        milestone.MilestoneLateToldFor = milestone.DueDate;
        await entry.Reference(task => task.Project).LoadAsync(cancellationToken);
        await notices.ProduceMilestoneLateAsync(milestone, IsChangedPast(entry) ? actor.PersonId : null, cancellationToken);
    }
}
