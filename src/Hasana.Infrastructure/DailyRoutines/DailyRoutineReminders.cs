using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyRoutines;

internal sealed class DailyRoutineReminders(HasanaDbContext db, IDailyRoutineKeeper keeper, IEnumerable<INoticeReceivers> channels, INoticeWriter writer, TimeProvider clock, ILogger<DailyRoutineReminders> logger) : IDailyRoutineReminders
{
    /// <summary>How many people are read at a time.</summary>
    private const int BATCH_SIZE = 500;

    public async Task QueueDueAsync(CancellationToken cancellationToken)
    {
        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar || !(await db.Organisations.AsNoTracking().SingleAsync(cancellationToken)).IsDailyRoutineReminderDue(calendar))
            return;

        bool isEveryoneDone = true;
        long[] personIds = [];
        do
        {
            long after = personIds.LastOrDefault();
            personIds = await db.People.Where(person => person.DeactivatedAt == null && person.Id > after).OrderBy(person => person.Id).Select(person => person.Id).Take(BATCH_SIZE).ToArrayAsync(cancellationToken);
            foreach (IGrouping<long, NoticeReceiver> receivers in (await FindReceiversAsync(personIds, cancellationToken)).GroupBy(receiver => receiver.PersonId))
                isEveryoneDone &= await TryRemindAsync(receivers.Key, receivers.ToList(), cancellationToken);
        } while (personIds.Length == BATCH_SIZE);

        if (isEveryoneDone)
            await SettleAsync(calendar, cancellationToken);
    }

    public async Task<NoticeMessage?> FindMessageAsync(NoticeDelivery delivery, CancellationToken cancellationToken) =>
        await keeper.FindLeftAsync(delivery.RecipientId, delivery.QueuedAt, cancellationToken) is { } left ? NoticeMessage.OfDailyRoutine(writer.WriteDailyRoutine(left), left) : null;

    /// <summary>The Push devices and Slack links that get a message now of the people with <paramref name="personIds" />.</summary>
    private async Task<IReadOnlyList<NoticeReceiver>> FindReceiversAsync(long[] personIds, CancellationToken cancellationToken)
    {
        List<NoticeReceiver> found = [];
        foreach (INoticeReceivers channel in channels)
        {
            ILookup<long, long> receivers = await channel.FindAsync(personIds, cancellationToken);
            found.AddRange(receivers.SelectMany(ids => ids.Select(id => new NoticeReceiver(ids.Key, channel.Channel, id))));
        }

        return found;
    }

    /// <summary>Queues today's reminder to <paramref name="receivers" />, all of the person with <paramref name="personId" />, when they have a step left; whether that worked.</summary>
    private async Task<bool> TryRemindAsync(long personId, IReadOnlyList<NoticeReceiver> receivers, CancellationToken cancellationToken)
    {
        try
        {
            await keeper.RemindAsync(personId, () => db.NoticeDeliveries.AddRange(receivers.Select(ToDelivery)), cancellationToken);
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Daily routine: queueing the reminder failed for PersonId={PersonId}; it is tried again at the next check.", personId);
            return false;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private NoticeDelivery ToDelivery(NoticeReceiver receiver)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return new NoticeDelivery { RecipientId = receiver.PersonId, Channel = receiver.Channel, ReceiverId = receiver.Id, QueuedAt = now, DueAt = now };
    }

    /// <summary>Notes that today's reminders went out, unless their time was moved meanwhile.</summary>
    private Task SettleAsync(WorkingCalendar calendar, CancellationToken cancellationToken) => db.ChangeHoldingOrganisationAsync(async () =>
    {
        Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
        DateOnly today = calendar.Today;
        if (!organisation.IsDailyRoutineReminderDue(new WorkingCalendar(new CalendarSettings(organisation.WorkWeek, organisation.TimeZone), clock)))
            return;

        organisation.DailyRoutineRemindedOn = today;
        await db.SaveChangesAsync(cancellationToken);
    });

    /// <summary>A Push device or Slack link of the person with <paramref name="PersonId" />, by its <paramref name="Id" /> in its channel.</summary>
    private readonly record struct NoticeReceiver(long PersonId, NoticeChannel Channel, long Id);
}
