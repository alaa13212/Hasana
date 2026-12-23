using Hasana.Application.Jobs;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DateChangeRecorder(HasanaDbContext db, IWorkChanges changes, INoticeProducer notices, IProjectActivityLog projectActivity, IJobQueue jobs) : IDateChangeRecorder
{
    public async Task RecordAsync(IReadOnlyList<MadeDateChange> made, CancellationToken cancellationToken)
    {
        if (made.Count == 0)
            return;

        Dictionary<MadeDateChange, ProjectActivity?> moved = made.ToDictionary(item => item, item => RecordMilestoneMoved(item.Task, item.Change.Due));
        await changes.SaveSoFarAsync(cancellationToken);
        foreach (MadeDateChange item in made)
        {
            item.Change.ActivityIds = item.Entries.Select(entry => entry.Id).ToArray();
            item.Change.MilestoneActivityId = moved[item]?.Id;
            db.DateChanges.Add(item.Change);
            if (!item.Change.IsNoticeHeld)
                await notices.ProduceDueDateChangeAsync(item.Task, DueDateNotice.From(item.Change), cancellationToken);
        }

        await changes.SaveSoFarAsync(cancellationToken);
        await jobs.EnqueueAtAsync(new TaskUndoExpiry(made[0].Change.Token), made[0].Change.ExpiresAt, cancellationToken);
    }

    public async Task RecordWithoutUndoAsync(TaskItem task, DueDateChange change, CancellationToken cancellationToken)
    {
        RecordMilestoneMoved(task, new DateMove(change.From, change.To));
        await notices.ProduceDueDateChangeAsync(task, DueDateNotice.From(change), cancellationToken);
    }

    /// <summary>Records in the project's activity that <paramref name="task" />, a Milestone, moved by <paramref name="due" />, and answers the entry; null for any other task or no move.</summary>
    private ProjectActivity? RecordMilestoneMoved(TaskItem task, DateMove due) =>
        task.IsMilestone && due.IsMoved ? projectActivity.Record(task.ProjectId, ProjectActivityChange.OfMilestoneMoved(task, due)) : null;
}
