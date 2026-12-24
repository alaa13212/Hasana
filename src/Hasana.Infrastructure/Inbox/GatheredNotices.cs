using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Inbox;

internal sealed class GatheredNotices(HasanaDbContext db, IEnumerable<INoticeChannel> channels) : IGatheredNotices
{
    private readonly List<Told> _gathered = [];

    /// <summary>The transaction of the change the notices were gathered in; null for a single save without one.</summary>
    private Guid? _transactionId;

    public void Add(Notice notice, IReadOnlyList<Person> recipients)
    {
        DropOfOtherChange();
        _gathered.AddRange(recipients.Select(recipient => new Told(notice, recipient)));
    }

    public async Task<bool> DeliverAsync(CancellationToken cancellationToken)
    {
        DropOfOtherChange();
        if (_gathered.Count == 0)
            return false;

        List<Told> kept = OnePerTask(_gathered);
        _gathered.Clear();
        List<DeliveredNotice> delivered = kept.Select(told => new DeliveredNotice(told.Notice, told.Recipient, InboxItem.Of(told.Notice, told.Recipient.Id))).ToList();
        db.InboxItems.AddRange(delivered.Select(told => told.Item));
        foreach (INoticeChannel channel in channels)
            await channel.DeliverAsync(delivered, cancellationToken);

        return true;
    }

    /// <summary>Of <paramref name="gathered" />, in its order, reminders, what is about no task and, for each person and task, what asks most.</summary>
    private static List<Told> OnePerTask(IReadOnlyList<Told> gathered)
    {
        HashSet<Told> most = gathered.Where(item => item.IsReducible)
            .GroupBy(item => (item.Recipient.Id, item.Notice.TaskId))
            .Select(told => told.MinBy(item => item.Notice.WeightFor(item.Recipient.Id))!)
            .ToHashSet<Told>(ReferenceEqualityComparer.Instance);
        return gathered.Where(item => !item.IsReducible || most.Contains(item)).ToList();
    }

    /// <summary>Drops what a change that was never saved left behind.</summary>
    private void DropOfOtherChange()
    {
        Guid? open = db.Database.CurrentTransaction?.TransactionId;
        if (open == _transactionId)
            return;

        _gathered.Clear();
        _transactionId = open;
    }

    private sealed record Told(Notice Notice, Person Recipient)
    {
        /// <summary>Whether it gives way to another notice about its task that asks more.</summary>
        public bool IsReducible => Notice is { TaskId: not null, IsReminder: false };
    }
}
