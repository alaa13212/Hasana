using Hasana.Application.Jobs;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DateChangeRecorder(HasanaDbContext db, IWorkChanges changes, INoticeProducer notices, IJobQueue jobs) : IDateChangeRecorder
{
    public async Task RecordAsync(IReadOnlyList<MadeDateChange> made, CancellationToken cancellationToken)
    {
        if (made.Count == 0)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        foreach (MadeDateChange item in made)
        {
            item.Change.ActivityIds = item.Entries.Select(entry => entry.Id).ToArray();
            db.DateChanges.Add(item.Change);
            if (!item.Change.IsNoticeHeld)
                await notices.ProduceDueDateChangeAsync(item.Task, DueDateNotice.From(item.Change), cancellationToken);
        }

        await changes.SaveSoFarAsync(cancellationToken);
        foreach (MadeDateChange item in made)
            await jobs.EnqueueAtAsync(new DateChangeExpiry(item.Change.Id), item.Change.ExpiresAt, cancellationToken);
    }
}
