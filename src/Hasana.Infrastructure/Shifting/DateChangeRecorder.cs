using Hasana.Application.Jobs;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Domain.Projects;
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

        Dictionary<MadeDateChange, ProjectActivity> moved = made.Where(item => item.Task.IsMilestone && item.Change.Due.IsMoved)
            .ToDictionary(item => item, item => projectActivity.Record(item.Task.ProjectId, ProjectActivityChange.OfMilestoneMoved(item.Task, item.Change.Due)));
        await changes.SaveSoFarAsync(cancellationToken);
        foreach (MadeDateChange item in made)
        {
            item.Change.ActivityIds = item.Entries.Select(entry => entry.Id).ToArray();
            item.Change.MilestoneActivityId = moved.GetValueOrDefault(item)?.Id;
            db.DateChanges.Add(item.Change);
            if (!item.Change.IsNoticeHeld)
                await notices.ProduceDueDateChangeAsync(item.Task, DueDateNotice.From(item.Change), cancellationToken);
        }

        await changes.SaveSoFarAsync(cancellationToken);
        foreach (MadeDateChange item in made)
            await jobs.EnqueueAtAsync(new DateChangeExpiry(item.Change.Id), item.Change.ExpiresAt, cancellationToken);
    }
}
