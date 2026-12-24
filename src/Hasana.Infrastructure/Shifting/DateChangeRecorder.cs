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

        Dictionary<MadeDateChange, ProjectActivity?> moved = made.ToDictionary(item => item, item => RecordMilestoneMoved(item.Task, new DateMove(item.Due.From, item.Due.To)));
        DateChange? first = made[0].Change;
        db.DateChanges.AddRange(made.Select(item => item.Change).OfType<DateChange>());
        if (first is not null)
            await changes.SaveSoFarAsync(cancellationToken);

        foreach (MadeDateChange item in made)
        {
            if (item.Change is { } change)
            {
                change.ActivityIds = item.Entries.Select(entry => entry.Id).ToArray();
                change.MilestoneActivityId = moved[item]?.Id;
            }

            if (item.Change is not { IsNoticeHeld: true })
                await notices.ProduceDueDateChangeAsync(item.Task, DueDateNotice.From(item.Due), cancellationToken);
        }

        if (first is null)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        await jobs.EnqueueAtAsync(new TaskUndoExpiry(first.Token), first.ExpiresAt, cancellationToken);
    }

    /// <summary>Records in the project's activity that <paramref name="task" />, a Milestone, moved by <paramref name="due" />, and answers the entry; null for any other task or no move.</summary>
    private ProjectActivity? RecordMilestoneMoved(TaskItem task, DateMove due) =>
        task.IsMilestone && due.IsMoved ? projectActivity.Record(task.ProjectId, ProjectActivityChange.OfMilestoneMoved(task, due)) : null;
}
