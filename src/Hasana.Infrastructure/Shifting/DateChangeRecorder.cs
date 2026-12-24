using Hasana.Application.Calendar;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DateChangeRecorder(HasanaDbContext db, IWorkChanges changes, INoticeProducer notices, IProjectActivityLog projectActivity, IWorkingCalendarService calendars, IJobQueue jobs, TimeProvider clock) : IDateChangeRecorder
{
    public async Task RecordAsync(IReadOnlyList<MadeDateChange> made, CancellationToken cancellationToken)
    {
        if (made.Count == 0)
            return;

        Dictionary<MadeDateChange, ProjectActivity?> moved = made.ToDictionary(item => item, item => RecordMilestoneMoved(item.Task, new DateMove(item.Due.From, item.Due.To)));
        await HoldLateMilestonesAsync(made, cancellationToken);
        DateChange? first = made[0].Change;
        if (first is not null)
            await changes.SaveSoFarAsync(cancellationToken);

        foreach (MadeDateChange item in made)
        {
            if (item.Change is { } change)
            {
                change.ActivityIds = item.Entries.Select(entry => entry.Id).ToArray();
                change.MilestoneActivityId = moved[item]?.Id;
                db.DateChanges.Add(change);
            }

            if (item.Change is not { IsNoticeHeld: true })
                await notices.ProduceDueDateChangeAsync(item.Task, DueDateNotice.From(item.Due), cancellationToken);
        }

        if (first is null)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        await jobs.EnqueueAtAsync(new TaskUndoExpiry(first.Token), first.ExpiresAt, cancellationToken);
    }

    /// <summary>Holds, with the other notices of each of <paramref name="made" /> that holds its own, the news that a Milestone moved to a date already passed.</summary>
    private async Task HoldLateMilestonesAsync(IReadOnlyList<MadeDateChange> made, CancellationToken cancellationToken)
    {
        List<MadeDateChange> holding = made.Where(item => item.Task.IsMilestone && item.Change is { IsNoticeHeld: true }).ToList();
        if (holding.Count == 0)
            return;

        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        foreach (MadeDateChange item in holding.Where(item => item.Task.HasMilestoneLateNewsOn(today)))
            item.Change!.HoldMilestoneLate(item.Task);
    }

    /// <summary>Records in the project's activity that <paramref name="task" />, a Milestone, moved by <paramref name="due" />, and answers the entry; null for any other task or no move.</summary>
    private ProjectActivity? RecordMilestoneMoved(TaskItem task, DateMove due) =>
        task.IsMilestone && due.IsMoved ? projectActivity.Record(task.ProjectId, ProjectActivityChange.OfMilestoneMoved(task, due)) : null;
}
